using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace NAudio.Vorbis.Player;

/// <summary>
/// Decodes an audio file. Reading and seeking are synchronized because the output device reads on its own thread.
/// </summary>
internal sealed class AudioSource : ISampleProvider, IDisposable
{
    private readonly Lock _lock = new();
    private readonly WaveStream _reader;
    private readonly VolumeSampleProvider _samples;

    private AudioSource(WaveStream reader, ISampleProvider samples, float volume)
    {
        _reader = reader;
        _samples = new VolumeSampleProvider(samples) { Volume = volume };
    }

    public static IReadOnlyList<string> SupportedExtensions { get; } = [".ogg", ".oga", ".wav", ".aiff", ".aif", ".mp3"];

    public WaveFormat WaveFormat => _samples.WaveFormat;

    public TimeSpan TotalTime => _reader.TotalTime;

    public TimeSpan CurrentTime
    {
        get
        {
            lock (_lock)
            {
                return _reader.CurrentTime;
            }
        }
    }

    /// <exception cref="NotSupportedException">If the file type is not supported.</exception>
    public static AudioSource Open(string path, float volume = 1)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();

        switch (extension)
        {
            case ".ogg" or ".oga":
                VorbisWaveReader vorbisReader = new(path);
                return new AudioSource(vorbisReader, vorbisReader, volume);

            case ".wav" or ".aiff" or ".aif" or ".mp3":
                AudioFileReader fileReader = new(path);
                return new AudioSource(fileReader, fileReader, volume);

            default:
                throw new NotSupportedException($"Unsupported file type '{extension}'. Supported: {string.Join(", ", SupportedExtensions)}");
        }
    }

    public int Read(Span<float> buffer)
    {
        lock (_lock)
        {
            return _samples.Read(buffer);
        }
    }

    public void Seek(TimeSpan time)
    {
        lock (_lock)
        {
            TimeSpan totalTime = _reader.TotalTime;
            _reader.CurrentTime = time < TimeSpan.Zero ? TimeSpan.Zero : time > totalTime ? totalTime : time;
        }
    }

    /// <summary>
    /// Moves to the next stream of a chained Ogg file. The <see cref="WaveFormat"/> may change.
    /// </summary>
    public bool MoveToNextStream()
    {
        lock (_lock)
        {
            if (_reader is not VorbisWaveReader vorbisReader || !vorbisReader.GetNextStreamIndex())
            {
                return false;
            }

            vorbisReader.CurrentStream = vorbisReader.NextStreamIndex.GetValueOrDefault();

            return true;
        }
    }

    public void Dispose() => _reader.Dispose();
}
