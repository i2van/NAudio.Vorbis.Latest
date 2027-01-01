using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

using NAudio.Wave;

namespace NAudio.Vorbis.Tests;

public class VorbisWaveReaderTests
{
    [Test]
    public async Task ReadsWholeFile()
    {
        using VorbisWaveReader reader = new(Assets.GetPath(Assets.Stereo));

        await Assert.That(reader.WaveFormat.Encoding).IsEqualTo(WaveFormatEncoding.IeeeFloat);
        await Assert.That(reader.WaveFormat.SampleRate).IsEqualTo(44100);
        await Assert.That(reader.WaveFormat.Channels).IsEqualTo(2);
        await Assert.That(reader.TotalTime).IsEqualTo(TimeSpan.FromSeconds(0.5));

        byte[] data = ReadToEnd(reader);

        await Assert.That(data.Length).IsEqualTo((int)reader.Length);
        await Assert.That(MemoryMarshal.Cast<byte, float>(data).ContainsAnyExcept(0f)).IsTrue();
    }

    [Test]
    public async Task ArrayAndSpanReadsReturnSameSamples()
    {
        // NVorbis seeking is not sample-accurate, so every read needs its own reader
        using VorbisWaveReader floatSpanReader = new(Assets.GetPath(Assets.Stereo));
        using VorbisWaveReader floatArrayReader = new(Assets.GetPath(Assets.Stereo));
        using VorbisWaveReader byteArrayReader = new(Assets.GetPath(Assets.Stereo));

        const int count = 4000;
        const int offset = 6;

        float[] fromFloatSpan = new float[count];
        await Assert.That(floatSpanReader.Read(fromFloatSpan.AsSpan())).IsEqualTo(count);

        float[] fromFloatArray = new float[offset + count];
        await Assert.That(floatArrayReader.Read(fromFloatArray, offset, count)).IsEqualTo(count);

        byte[] fromByteArray = new byte[offset + count * sizeof(float)];
        await Assert.That(byteArrayReader.Read(fromByteArray, offset, count * sizeof(float))).IsEqualTo(count * sizeof(float));

        await Assert.That(fromFloatArray.AsSpan(offset).SequenceEqual(fromFloatSpan)).IsTrue();
        await Assert.That(fromByteArray.AsSpan(offset).SequenceEqual(MemoryMarshal.AsBytes(fromFloatSpan.AsSpan()))).IsTrue();
    }

    [Test]
    public async Task ReadsOnlyWholeFrames()
    {
        using VorbisWaveReader reader = new(Assets.GetPath(Assets.Stereo));
        int blockAlign = reader.WaveFormat.BlockAlign;

        await Assert.That(reader.Read(new byte[blockAlign * 2 + 5])).IsEqualTo(blockAlign * 2);
        await Assert.That(reader.Read(Span<byte>.Empty)).IsEqualTo(0);
        await Assert.That(reader.Read(Span<float>.Empty)).IsEqualTo(0);
        await Assert.That(reader.Read(new byte[blockAlign - 1])).IsEqualTo(0);
    }

    [Test]
    public async Task SeeksWithinBounds()
    {
        using VorbisWaveReader reader = new(Assets.GetPath(Assets.Stereo));

        reader.CurrentTime = TimeSpan.FromSeconds(0.25);

        await Assert.That(reader.CurrentTime).IsEqualTo(TimeSpan.FromSeconds(0.25));
        await Assert.That(ReadToEnd(reader).Length).IsEqualTo((int)reader.Length / 2);
        await Assert.That(() => reader.Position = -1).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => reader.Position = reader.Length + 1).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    [Arguments(0)]
    [Arguments(12)]
    [Arguments(293)]
    public async Task ReadsAfterSeekingNearEndFromEnd(int framesBeforeEnd)
    {
        using VorbisWaveReader reader = new(Assets.GetPath(Assets.Stereo));
        ReadToEnd(reader);

        reader.Position = reader.Length - framesBeforeEnd * reader.WaveFormat.BlockAlign;

        // NVorbis used to loop forever here
        byte[] data = await Task.Run(() => ReadToEnd(reader)).WaitAsync(TimeSpan.FromSeconds(10));
        await Assert.That(data.Length).IsGreaterThan(0);
    }

    [Test]
    public async Task SwitchesToNextChainedStream()
    {
        using VorbisWaveReader reader = new(Assets.OpenChained(), true);
        ReadToEnd(reader);

        await Assert.That(reader.GetNextStreamIndex()).IsTrue();
        reader.CurrentStream = reader.NextStreamIndex!.Value;

        await Assert.That(reader.WaveFormat.SampleRate).IsEqualTo(22050);
        await Assert.That(reader.WaveFormat.Channels).IsEqualTo(1);
        await Assert.That(ReadToEnd(reader).Length).IsEqualTo((int)reader.Length);
        await Assert.That(reader.GetNextStreamIndex()).IsFalse();
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ClosesStreamOnlyWhenRequested(bool closeOnDispose)
    {
        using MemoryStream stream = new(await File.ReadAllBytesAsync(Assets.GetPath(Assets.Stereo)));

        new VorbisWaveReader(stream, closeOnDispose).Dispose();

        await Assert.That(stream.CanRead).IsEqualTo(!closeOnDispose);
    }

    [Test]
    public async Task RejectsNonVorbisData()
    {
        using MemoryStream stream = new(new byte[4096]);

        await Assert.That(() => new VorbisWaveReader(stream)).Throws<ArgumentException>();
    }

    [Test]
    [Arguments(TestAudio.Stereo)]
    [Arguments(TestAudio.Mono)]
    public async Task DecodesSamplesInRange(string file)
    {
        using VorbisWaveReader reader = TestAudio.Open(file);

        float[] samples = [.. MemoryMarshal.Cast<byte, float>(ReadToEnd(reader))];

        await Assert.That(samples).IsNotEmpty();
        await Assert.That(samples.All(static sample => sample is >= -1.5f and <= 1.5f)).IsTrue();
    }

    [Test]
    public async Task ExposesVendorCommentsAndStats()
    {
        using VorbisWaveReader reader = TestAudio.Open(TestAudio.Stereo);

        await Assert.That(reader.Vendor).IsNotEmpty();
        await Assert.That(reader.Comments.Any(static comment => comment.StartsWith("TITLE=", StringComparison.OrdinalIgnoreCase))).IsTrue();
        await Assert.That(reader.StreamCount).IsEqualTo(1);
        await Assert.That(reader.Stats.Length).IsEqualTo(1);
    }

    private static byte[] ReadToEnd(VorbisWaveReader reader)
    {
        using MemoryStream data = new();
        reader.CopyTo(data);

        return data.ToArray();
    }
}
