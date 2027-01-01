using System;
using System.Collections.Generic;
using System.IO;

using NAudio.Wave;

using NVorbis;
using NVorbis.Contracts;
using NVorbis.Ogg;

using IContainerReader = NVorbis.Contracts.IContainerReader;
using IPacketProvider = NVorbis.Contracts.IPacketProvider;

namespace NAudio.Vorbis;

/// <summary>
/// An <see cref="ISampleProvider"/> that decodes Ogg Vorbis streams, and can switch between the streams of a chained file.
/// </summary>
public sealed class VorbisSampleProvider : ISampleProvider, IDisposable
{
    private readonly LinkedList<IStreamDecoder> _streamDecoders = [];

    private IContainerReader? _containerReader;
    private IStreamDecoder? _streamDecoder;

    private WaveFormat? _waveFormat;

    private bool _hasEnded;
    private bool _currentRemoved;
    private bool _totalSamplesUnavailable;

    /// <summary>
    /// Creates a new instance of <see cref="VorbisSampleProvider"/> reading from the stream specified.
    /// </summary>
    /// <param name="sourceStream">The stream to read Ogg Vorbis data from.</param>
    /// <param name="closeOnDispose"><see langword="true"/> to close <paramref name="sourceStream"/> when this instance is disposed.</param>
    /// <exception cref="ArgumentException">The stream is not an Ogg container with a Vorbis stream.</exception>
    public VorbisSampleProvider(Stream sourceStream, bool closeOnDispose = false)
    {
        _containerReader = new ContainerReader(sourceStream, closeOnDispose)
        {
            NewStreamCallback = ProcessNewStream
        };
        CanSeek = _containerReader.CanSeek;
        if (!_containerReader.TryInit()) throw new ArgumentException("Could not initialize container!");

        if (!GetNextDecoder(true).HasValue)
        {
            throw new InvalidOperationException("Container initialized, but no stream found?");
        }
    }

    /// <summary>
    /// Creates a new instance of <see cref="VorbisSampleProvider"/> that decodes the packets of the <see cref="IPacketProvider"/> specified.
    /// </summary>
    /// <param name="packetProvider">The packet provider to read from.</param>
    public VorbisSampleProvider(IPacketProvider packetProvider)
        : this(new StreamDecoder(packetProvider), packetProvider.CanSeek)
    {
    }

    /// <summary>
    /// Creates a new instance of <see cref="VorbisSampleProvider"/> that reads from a single decoder stream.
    /// </summary>
    /// <param name="streamDecoder">The decoder to read from.</param>
    /// <param name="allowSeek">Sets whether to allow seek operations to be attempted on this stream.
    /// Note that setting this to <see langword="true"/> when the underlying stream does not support it
    /// will still generate an exception from the decoder when attempting seek operations.</param>
    public VorbisSampleProvider(IStreamDecoder streamDecoder, bool allowSeek)
    {
        _streamDecoders.AddLast(streamDecoder);
        SwitchToDecoder(streamDecoder);
        CanSeek = allowSeek;
    }

    /// <summary>
    /// Gets the number of streams currently known by this instance.
    /// </summary>
    public int StreamCount => _streamDecoders.Count;

    /// <summary>
    /// Gets the <see cref="WaveFormat"/> of the current stream, always 32 bit IEEE float.
    /// </summary>
    public WaveFormat WaveFormat => _waveFormat.GetValueOrThrowIfNull();

    /// <summary>
    /// Gets the position of the current stream, in samples per channel.
    /// </summary>
    public long SamplePosition => (_streamDecoder?.SamplePosition).GetValueOrThrowIfNull();

    /// <summary>
    /// Gets whether the current stream can seek.
    /// </summary>
    public bool CanSeek { get; }

    /// <summary>
    /// Gets the length of the current stream, in samples per channel.
    /// </summary>
    /// <remarks>This is the length the Vorbis stream states, which for some files does not match the number of samples that actually decode.
    /// It is not available when the source cannot seek.</remarks>
    public long Length => (_streamDecoder?.TotalSamples).GetValueOrThrowIfNull();

    /// <summary>
    /// Gets the <see cref="IStreamStats"/> instance for the current stream.
    /// </summary>
    public IStreamStats Stats => (_streamDecoder?.Stats).GetValueOrThrowIfNull();

    /// <summary>
    /// Gets the <see cref="ITagData"/> instance for the current stream.
    /// </summary>
    public ITagData Tags => (_streamDecoder?.Tags).GetValueOrThrowIfNull();

    /// <summary>
    /// Gets the encoder's upper bitrate of the current stream.
    /// </summary>
    public int UpperBitrate => (_streamDecoder?.UpperBitrate).GetValueOrThrowIfNull();

    /// <summary>
    /// Gets the encoder's nominal bitrate of the current stream.
    /// </summary>
    public int NominalBitrate => (_streamDecoder?.NominalBitrate).GetValueOrThrowIfNull();

    /// <summary>
    /// Gets the encoder's lower bitrate of the current stream.
    /// </summary>
    public int LowerBitrate => (_streamDecoder?.LowerBitrate).GetValueOrThrowIfNull();

    /// <summary>
    /// Raised when the current stream has been fully read.
    /// </summary>
    public event EventHandler<EndOfStreamEventArgs>? EndOfStream;

    /// <summary>
    /// Raised when a new stream is selected that has a different <see cref="WaveFormat"/> than the previous stream.
    /// </summary>
    public event EventHandler? WaveFormatChange;

    /// <summary>
    /// Raised when a new stream is selected that has the same <see cref="WaveFormat"/> as the previous stream.
    /// </summary>
    public event EventHandler? StreamChange;

    /// <summary>
    /// Reads decoded audio data from the current stream.
    /// </summary>
    /// <param name="buffer">The buffer to write the data to.</param>
    /// <param name="offset">The offset into <paramref name="buffer"/> to start writing data.</param>
    /// <param name="count">The number of values to write. If it is not a multiple of <see cref="WaveFormat.Channels"/>, the trailing partial sample frame is not filled.</param>
    /// <returns>The number of values written to <paramref name="buffer"/>, or 0 at the end of the stream or when the next stream has a different <see cref="WaveFormat"/>.</returns>
    public int Read(float[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <summary>
    /// Reads decoded audio data from the current stream.
    /// </summary>
    /// <param name="buffer">The buffer to write the data to. If its length is not a multiple of <see cref="WaveFormat.Channels"/>, the trailing partial sample frame is not filled.</param>
    /// <returns>The number of values written to <paramref name="buffer"/>, or 0 at the end of the stream or when the next stream has a different <see cref="WaveFormat"/>.</returns>
    public int Read(Span<float> buffer)
    {
        // the decoder requires whole frames, but callers are free to pass any length
        int count = buffer.Length - buffer.Length % WaveFormat.Channels;
        if (count == 0 || _streamDecoder is null || _currentRemoved)
        {
            return default;
        }

        long remaining = GetRemainingValues(_streamDecoder);
        if (_streamDecoder.IsEndOfStream || remaining <= 0)
        {
            if (_hasEnded)
            {
                // we've ended and don't have any data, so just bail
                return default;
            }

            EndOfStreamEventArgs eosea = new();
            EndOfStream?.Invoke(this, eosea);
            _hasEnded = true;
            if (!eosea.AdvanceToNextStream || (GetNextDecoder(eosea.KeepStream) ?? true))
            {
                return default;
            }

            remaining = GetRemainingValues(_streamDecoder);
        }

        // Never ask for more than is left: reading past the end makes NVorbis 0.10.5 loop forever (naudio/Vorbis#16, NVorbis#40).
        count = (int)Math.Clamp(remaining, 0, count);

        // NVorbis 1.0 marks this overload obsolete, but 0.10.5 has no other.
#pragma warning disable CS0618
        return _streamDecoder.Read(buffer, 0, count);
#pragma warning restore CS0618
    }

    /// <summary>
    /// Seeks the current stream to the sample position specified.
    /// </summary>
    /// <param name="samplePosition">The position to seek to, in samples per channel.</param>
    /// <returns>The sample position sought to.</returns>
    /// <remarks>Seeking is not sample-accurate: the audio can resume a few hundred samples away from the position returned.</remarks>
    /// <exception cref="InvalidOperationException">The stream does not support seeking.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or beyond <see cref="Length"/>.</exception>
    public long Seek(long samplePosition)
    {
        if (!CanSeek) throw new InvalidOperationException("Cannot seek underlying stream!");
        if (samplePosition < 0 || samplePosition > _streamDecoder?.TotalSamples) throw new ArgumentOutOfRangeException(nameof(samplePosition));

        if (_streamDecoder is null) return default;

        // NVorbis throws when seeking to the very end, so stop at the last sample.
        SeekTo(_streamDecoder, Math.Clamp(samplePosition, 0, Math.Max(0, _streamDecoder.TotalSamples - 1)));

        return _streamDecoder.SamplePosition;
    }

    /// <summary>
    /// Removes the stream at the index specified from the internal list and cleans up its resources.
    /// </summary>
    /// <param name="index">The index of the stream to remove.</param>
    /// <exception cref="InvalidOperationException">This instance was not created from a <see cref="Stream"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There is no stream with this index.</exception>
    public void RemoveStream(int index) => FindStreamNode(index, ForgetStreamAction);

    /// <summary>
    /// Switches to the stream at the index specified.
    /// </summary>
    /// <param name="index">The index of the stream to switch to.</param>
    /// <returns><see langword="true"/> if the newly selected stream has a different sample rate or number of channels than the previous one, otherwise <see langword="false"/>.</returns>
    /// <exception cref="InvalidOperationException">This instance was not created from a <see cref="Stream"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">There is no stream with this index.</exception>
    public bool SwitchStreams(int index) => FindStreamNode(index, SwitchStreamsAction);

    /// <summary>
    /// Finds all available streams in the container.
    /// </summary>
    /// <exception cref="InvalidOperationException">The container does not support seeking.</exception>
    public void FindAllStreams()
    {
        if (!CanSeek)
        {
            if (_containerReader is null) throw new InvalidOperationException("No container loaded!");
            throw new InvalidOperationException("Cannot seek container!  Will discover streams as they are encountered.");
        }

        while (_containerReader?.FindNextStream() == true)
        {
            // Have no idea.
        }
    }

    /// <summary>
    /// Finds the next available stream in the container.
    /// </summary>
    /// <returns><see langword="true"/> if another Vorbis stream was found, otherwise <see langword="false"/>. Always <see langword="false"/> when the container does not support seeking.</returns>
    public bool FindNextStream()
    {
        if (_containerReader?.CanSeek ?? false)
        {
            IStreamDecoder? lastStream = _streamDecoders.Last?.Value;
            while (_containerReader.FindNextStream() && lastStream == _streamDecoders.Last?.Value)
            {
                // Have no idea.
            }

            return _streamDecoders.Last is not null && lastStream != _streamDecoders.Last.Value;
        }

        return false;
    }

    /// <summary>
    /// Cleans up resources used by this instance.
    /// </summary>
    public void Dispose()
    {
        bool foundCurrent = false;
        foreach (IStreamDecoder? decoder in _streamDecoders)
        {
            foundCurrent |= decoder == _streamDecoder;
            decoder.Dispose();
        }

        _streamDecoders.Clear();

        if (!foundCurrent)
        {
            _streamDecoder?.Dispose();
        }

        _containerReader?.Dispose();
        _containerReader = null;
    }

    private static void SeekTo(IStreamDecoder streamDecoder, long samplePosition)
    {
        long start = samplePosition;
        for (long stepBack = 4096;; stepBack *= 2)
        {
            // NVorbis trims the last packet by the position preceding the seek. If that is not 0, then reading after seeking near the end never returns.
            streamDecoder.SeekTo(0);

            try
            {
                streamDecoder.SeekTo(start);
                break;
            }
            catch (InvalidDataException) when (start > 0)
            {
                // NVorbis cannot seek into the last page of some files (NVorbis#39), so start earlier and decode up to the position.
                start = Math.Max(0, samplePosition - stepBack);
            }
        }

        if (start == samplePosition)
        {
            return;
        }

        float[] skipped = new float[4096 * streamDecoder.Channels];
        while (streamDecoder.SamplePosition < samplePosition)
        {
            int count = (int)Math.Min(skipped.Length, (samplePosition - streamDecoder.SamplePosition) * streamDecoder.Channels);
#pragma warning disable CS0618
            if (streamDecoder.Read(skipped, 0, count) == 0)
#pragma warning restore CS0618
            {
                break;
            }
        }
    }

    private long GetRemainingValues(IStreamDecoder streamDecoder)
    {
        // the total is only known when the container can seek
        if (CanSeek && !_totalSamplesUnavailable)
        {
            try
            {
                return (streamDecoder.TotalSamples - streamDecoder.SamplePosition) * streamDecoder.Channels;
            }
            catch (NotSupportedException)
            {
                // created with allowSeek set for a source which cannot seek
                _totalSamplesUnavailable = true;
            }
        }

        return long.MaxValue;
    }

    private bool ProcessNewStream(IPacketProvider packetProvider)
    {
        IStreamDecoder decoder;
        try
        {
            decoder = new StreamDecoder(packetProvider);
        }
        catch (Exception ex)
        {
            // an exception here probably means the packet provider returned non-Vorbis data, so warn and reject the stream
            System.Diagnostics.Trace.TraceWarning($"Could not load stream {packetProvider.StreamSerial} due to error: {ex.Message}");

            return false;
        }

        _streamDecoders.AddLast(decoder);

        return true;
    }

    private bool? GetNextDecoder(bool keepOldDecoder)
    {
        // look for the next unplayed decoder after our current decoder
        LinkedListNode<IStreamDecoder>? node;
        if (_streamDecoder is null)
        {
            // first stream...
            node = _streamDecoders.First;
        }
        else
        {
            // the current decoder does not always report its end, see GetRemainingValues
            node = _streamDecoders.Find(_streamDecoder)?.Next;
            while (node is not null && node.Value.IsEndOfStream)
            {
                node = node.Next;
            }
        }

        // clean up and remove the old decoder if we're not keeping it
        if (!keepOldDecoder && _streamDecoder is not null)
        {
            _streamDecoders.Remove(_streamDecoder);
            _streamDecoder.Dispose();
            _currentRemoved = true;
        }

        // finally, if we still don't have a valid decoder, try to find a new stream in the container
        if (node is null && FindNextStream())
        {
            node = _streamDecoders.Last;
        }

        // switch to the new decoder, if one was found
        return node is not null ? SwitchToDecoder(node.Value) : null;
    }

    private bool SwitchToDecoder(IStreamDecoder nextDecoder)
    {
        _streamDecoder = nextDecoder;
        _hasEnded = false;
        _currentRemoved = false;

        int channels = _waveFormat?.Channels ?? default;
        int sampleRate = _waveFormat?.SampleRate ?? default;
        _waveFormat = WaveFormat.CreateIeeeFloatWaveFormat(_streamDecoder.SampleRate, _streamDecoder.Channels);

        if (channels != _waveFormat.Channels || sampleRate != _waveFormat.SampleRate)
        {
            WaveFormatChange?.Invoke(this, EventArgs.Empty);

            return true;
        }

        StreamChange?.Invoke(this, EventArgs.Empty);

        return false;
    }

    private delegate T NodeFoundAction<out T>(LinkedListNode<IStreamDecoder> node);

    private T? FindStreamNode<T>(int index, NodeFoundAction<T> action)
    {
        if (_containerReader is null) throw new InvalidOperationException("Cannot operate on more than the current stream if not loaded from stream!");
        if (index < 0) throw new ArgumentOutOfRangeException(nameof(index));

        LinkedListNode<IStreamDecoder>? node = _streamDecoders.First;
        int count = -1;
        while (++count < index)
        {
            if (node?.Next is null && !FindNextStream())
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            node = node?.Next;
        }

        return node is not null ? action(node) : default;
    }

    private bool ForgetStreamAction(LinkedListNode<IStreamDecoder> node)
    {
        node.Value.Dispose();
        _streamDecoders.Remove(node);

        return false;
    }

    private bool SwitchStreamsAction(LinkedListNode<IStreamDecoder> node)
    {
        return SwitchToDecoder(node.Value);
    }

    internal int GetCurrentStreamIndex()
    {
        int cnt = -1;
        LinkedListNode<IStreamDecoder>? node = _streamDecoders.First;
        while (node is not null)
        {
            ++cnt;
            if (node.Value == _streamDecoder)
            {
                break;
            }
            node = node.Next;
        }

        return cnt;
    }

    internal int? GetNextStreamIndex()
    {
        if (_containerReader is null) return null;

        int cnt = -1;
        LinkedListNode<IStreamDecoder>? node = _streamDecoders.First;

        while (node is not null)
        {
            ++cnt;
            IStreamDecoder? sd = node.Value;
            node = node.Next;
            if (sd == _streamDecoder)
            {
                break;
            }
        }

        if (node is not null)
        {
            // if we have a node, that means we have at least one known stream after the current one
            return cnt + 1;
        }

        // if we get here, we're out of known streams...

        // if we don't need the current stream or the container can seek, we can try for more...
        if (_containerReader.CanSeek || _streamDecoder?.IsEndOfStream == true)
        {
            ++cnt;
            while (_containerReader.FindNextStream())
            {
                if (_streamDecoders.Count > cnt)
                {
                    return cnt;
                }
            }
        }

        // no more streams
        return null;
    }
}