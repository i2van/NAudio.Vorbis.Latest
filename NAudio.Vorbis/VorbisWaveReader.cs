using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

using NAudio.Wave;
using NVorbis.Contracts;

namespace NAudio.Vorbis;

/// <summary>
/// A <see cref="WaveStream"/> that decodes an Ogg Vorbis stream to 32 bit IEEE float samples.
/// </summary>
public class VorbisWaveReader : WaveStream, ISampleProvider
{
    private VorbisSampleProvider? _sampleProvider;

    /// <summary>
    /// Creates a new instance of <see cref="VorbisWaveReader"/> reading from the file specified.
    /// </summary>
    /// <param name="fileName">The path of the Ogg Vorbis file to read. The file is closed when this instance is disposed.</param>
    /// <exception cref="ArgumentException">The file is not an Ogg container with a Vorbis stream.</exception>
    public VorbisWaveReader(string fileName)
        : this(File.OpenRead(fileName), true)
    {
    }

    /// <summary>
    /// Creates a new instance of <see cref="VorbisWaveReader"/> reading from the stream specified.
    /// </summary>
    /// <param name="stream">The stream to read Ogg Vorbis data from.</param>
    /// <param name="closeOnDispose"><see langword="true"/> to close <paramref name="stream"/> when this instance is disposed.</param>
    /// <exception cref="ArgumentException">The stream is not an Ogg container with a Vorbis stream.</exception>
    public VorbisWaveReader(Stream stream, bool closeOnDispose = false)
    {
        // To maintain consistent semantics with v1.1, we don't expose the events and auto-advance / stream removal features of VorbisSampleProvider.
        // If one wishes to use those features, they should really use VorbisSampleProvider directly...
        _sampleProvider = new VorbisSampleProvider(stream, closeOnDispose);
    }

    /// <summary>
    /// Gets the <see cref="WaveFormat"/> of the current stream, always 32 bit IEEE float.
    /// </summary>
    public override WaveFormat WaveFormat => (_sampleProvider?.WaveFormat).GetValueOrThrowIfNull();

    /// <summary>
    /// Gets the length of the current stream, in bytes.
    /// </summary>
    /// <remarks>This is derived from the length the Vorbis stream states, which for some files does not match the number of samples that actually decode.
    /// It is not available when the source cannot seek.</remarks>
    public override long Length => (_sampleProvider?.Length).GetValueOrThrowIfNull()  * (_sampleProvider?.WaveFormat?.BlockAlign).GetValueOrThrowIfNull();

    /// <summary>
    /// Gets or sets the position within the current stream, in bytes.
    /// </summary>
    /// <remarks>Seeking is not sample-accurate: the audio can resume a few hundred samples away from the position set.</remarks>
    /// <exception cref="InvalidOperationException">The stream does not support seeking.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or beyond <see cref="Length"/>.</exception>
    public override long Position
    {
        get => (_sampleProvider?.SamplePosition).GetValueOrThrowIfNull() * (_sampleProvider?.WaveFormat?.BlockAlign).GetValueOrThrowIfNull();
        set
        {
            if (_sampleProvider?.CanSeek == false) throw new InvalidOperationException("Cannot seek!");
            if (value < 0 || value > Length) throw new ArgumentOutOfRangeException(nameof(value));

            _sampleProvider?.Seek(value / (_sampleProvider.WaveFormat?.BlockAlign).GetValueOrThrowIfNull());
        }
    }

    /// <summary>
    /// Reads decoded audio into the buffer specified.
    /// </summary>
    /// <param name="buffer">The buffer to fill with 32 bit IEEE float samples.</param>
    /// <param name="offset">The offset into <paramref name="buffer"/> to start writing at.</param>
    /// <param name="count">The maximum number of bytes to write. Only whole sample frames are written.</param>
    /// <returns>The number of bytes written to <paramref name="buffer"/>, or 0 at the end of the stream.</returns>
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <summary>
    /// Reads decoded audio into the buffer specified.
    /// </summary>
    /// <param name="buffer">The buffer to fill with 32 bit IEEE float samples. Only whole sample frames are written.</param>
    /// <returns>The number of bytes written to <paramref name="buffer"/>, or 0 at the end of the stream.</returns>
    public override int Read(Span<byte> buffer) => Read(MemoryMarshal.Cast<byte, float>(buffer)) * sizeof(float);

    /// <summary>
    /// Reads decoded audio into the sample buffer specified.
    /// </summary>
    /// <param name="buffer">The buffer to fill with samples.</param>
    /// <param name="offset">The offset into <paramref name="buffer"/> to start writing at.</param>
    /// <param name="count">The maximum number of samples to write. Only whole sample frames are written.</param>
    /// <returns>The number of samples written to <paramref name="buffer"/>, or 0 at the end of the stream.</returns>
    public int Read(float[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    /// <summary>
    /// Reads decoded audio into the sample buffer specified.
    /// </summary>
    /// <param name="buffer">The buffer to fill with samples. Only whole sample frames are written.</param>
    /// <returns>The number of samples written to <paramref name="buffer"/>, or 0 at the end of the stream.</returns>
    public int Read(Span<float> buffer)
    {
        return (_sampleProvider?.Read(buffer)).GetValueOrThrowIfNull();
    }

    /// <summary>
    /// Gets the number of Vorbis streams currently known in the container.
    /// </summary>
    public int StreamCount => (_sampleProvider?.StreamCount).GetValueOrThrowIfNull();

    /// <summary>
    /// Gets or sets the index of the next stream to switch to, if one has been found by <see cref="GetNextStreamIndex"/>.
    /// </summary>
    public int? NextStreamIndex { get; set; }

    /// <summary>
    /// Looks for another Vorbis stream after the current one, storing its index in <see cref="NextStreamIndex"/>.
    /// </summary>
    /// <returns><see langword="true"/> if another stream was found, otherwise <see langword="false"/>. Always <see langword="false"/> when <see cref="NextStreamIndex"/> is already set.</returns>
    public bool GetNextStreamIndex()
    {
        if (!NextStreamIndex.HasValue)
        {
            NextStreamIndex = _sampleProvider?.GetNextStreamIndex();
            return NextStreamIndex.HasValue;
        }

        return false;
    }

    /// <summary>
    /// Gets or sets the index of the Vorbis stream being decoded. Setting it clears <see cref="NextStreamIndex"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no stream with this index.</exception>
    public int CurrentStream
    {
        get => (_sampleProvider?.GetCurrentStreamIndex()).GetValueOrThrowIfNull();
        set
        {
            _sampleProvider?.SwitchStreams(value);

            NextStreamIndex = null;
        }
    }

    /// <summary>
    /// Gets the encoder's upper bitrate of the current stream.
    /// </summary>
    public int UpperBitrate => (_sampleProvider?.UpperBitrate).GetValueOrThrowIfNull();

    /// <summary>
    /// Gets the encoder's nominal bitrate of the current stream.
    /// </summary>
    public int NominalBitrate => (_sampleProvider?.NominalBitrate).GetValueOrThrowIfNull();

    /// <summary>
    /// Gets the encoder's lower bitrate of the current stream.
    /// </summary>
    public int LowerBitrate => (_sampleProvider?.LowerBitrate).GetValueOrThrowIfNull();

    /// <summary>
    /// Gets the encoder's vendor string for the current stream.
    /// </summary>
    public string Vendor => (_sampleProvider?.Tags.EncoderVendor).GetValueOrThrowIfNull();

    /// <summary>
    /// Gets the comments in the current stream, as <c>name=value</c>.
    /// </summary>
    public string[] Comments => (_sampleProvider?.Tags.All.SelectMany(static keyValuePair => keyValuePair.Value, static (keyValuePair, Item) => $"{keyValuePair.Key}={Item}").ToArray()).GetValueOrThrowIfNull();

    /// <summary>
    /// Gets the stats of the current stream, as a single-element array.
    /// </summary>
    public IStreamStats[] Stats => [ (_sampleProvider?.Stats).GetValueOrThrowIfNull() ];

    /// <summary>
    /// Cleans up resources used by this instance.
    /// </summary>
    /// <param name="disposing"><see langword="true"/> when called from <see cref="Stream.Dispose()"/>.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _sampleProvider?.Dispose();
            _sampleProvider = null;
        }

        base.Dispose(disposing);
    }
}