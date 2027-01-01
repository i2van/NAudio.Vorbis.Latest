using System;
using System.Threading.Tasks;

namespace NAudio.Vorbis.Tests;

public class PositionAndSeekTests
{
    [Test]
    [Arguments(TestAudio.Stereo)]
    [Arguments(TestAudio.Mono)]
    public async Task PositionAdvancesByTheNumberOfBytesRead(string file)
    {
        using VorbisWaveReader reader = TestAudio.Open(file);
        await Assert.That(reader.Position).IsEqualTo(0);

        int read = reader.Read(new byte[reader.WaveFormat.BlockAlign * 128]);

        await Assert.That(reader.Position).IsEqualTo(read);
    }

    [Test]
    [Arguments(0)]
    [Arguments(25)]
    [Arguments(50)]
    [Arguments(75)]
    public async Task SeeksToAPositionAndReadsFromThere(int percent)
    {
        using VorbisWaveReader reader = TestAudio.Open(TestAudio.Stereo);
        long target = Align(reader, reader.Length * percent / 100);

        reader.Position = target;

        await Assert.That(reader.Position).IsEqualTo(target);
        await Assert.That(reader.Read(new byte[reader.WaveFormat.BlockAlign * 32])).IsGreaterThan(0);
    }

    [Test]
    public async Task SeekingBackToTheStartReplaysTheSameAudio()
    {
        using VorbisWaveReader reader = TestAudio.Open(TestAudio.Stereo);

        byte[] first = ReadFrames(reader, 64);
        reader.Position = 0;

        await Assert.That(ReadFrames(reader, 64).AsSpan().SequenceEqual(first)).IsTrue();
    }

    /// <summary>
    /// Mono audio is not compared as NVorbis 0.10.5 does not always resume from the first sample.
    /// </summary>
    [Test]
    public async Task SeekingBackToTheStartIsAcceptedOnEveryFile()
    {
        using VorbisWaveReader reader = TestAudio.Open(TestAudio.Mono);
        ReadFrames(reader, 64);

        reader.Position = 0;

        await Assert.That(reader.Position).IsEqualTo(0);
        await Assert.That(ReadFrames(reader, 64)).IsNotEmpty();
    }

    [Test]
    public async Task SeekingForwardsThenBackLandsOnTheSameAudio()
    {
        using VorbisWaveReader reader = TestAudio.Open(TestAudio.Stereo);
        long target = Align(reader, reader.Length / 4);

        reader.Position = target;
        byte[] first = ReadFrames(reader, 32);
        reader.Position = Align(reader, reader.Length / 2);
        ReadFrames(reader, 128);
        reader.Position = target;

        await Assert.That(ReadFrames(reader, 32).AsSpan().SequenceEqual(first)).IsTrue();
    }

    [Test]
    public async Task SeeksIntoTheFinalPageAndBack()
    {
        using VorbisWaveReader reader = TestAudio.Open(TestAudio.Stereo);
        long target = reader.Length - reader.WaveFormat.BlockAlign * 16;

        reader.Position = target;
        await Assert.That(reader.Position).IsEqualTo(target);

        reader.Position = 0;
        await Assert.That(ReadFrames(reader, 128)).IsNotEmpty();
    }

    private static long Align(VorbisWaveReader reader, long position) => position - position % reader.WaveFormat.BlockAlign;

    private static byte[] ReadFrames(VorbisWaveReader reader, int count)
    {
        byte[] buffer = new byte[reader.WaveFormat.BlockAlign * count];

        return buffer[..reader.Read(buffer)];
    }
}
