using System;
using System.Threading.Tasks;

using NAudio.Vorbis.Player;

namespace NAudio.Vorbis.Tests;

public class PlayerTests
{
    [Test]
    [Arguments("90", 90)]
    [Arguments("1.5", 1.5)]
    [Arguments("1:30", 90)]
    [Arguments("90:00", 5400)]
    [Arguments("1:02:03.25", 3723.25)]
    public async Task ParsesTime(string text, double seconds)
    {
        await Assert.That(PlaybackTime.TryParse(text, out TimeSpan time)).IsTrue();
        await Assert.That(time).IsEqualTo(TimeSpan.FromSeconds(seconds));
    }

    [Test]
    [Arguments("")]
    [Arguments("-1")]
    [Arguments("1:60")]
    [Arguments("1:60:00")]
    [Arguments("1:2:3:4")]
    [Arguments("10\n")]
    [Arguments("1s")]
    public async Task RejectsInvalidTime(string text) =>
        await Assert.That(PlaybackTime.TryParse(text, out _)).IsFalse();

    [Test]
    [Arguments("stereo.ogg")]
    [Arguments("stereo24.wav")]
    [Arguments("stereo.aiff")]
    public async Task DecodesSupportedFile(string name) => await AssertDecodes(name);

#if WINDOWS
    // Decoded by Media Foundation
    [Test]
    public async Task DecodesMp3() => await AssertDecodes("stereo.mp3");
#endif

    [Test]
    public async Task RejectsUnsupportedFileType() =>
        await Assert.That(static () => AudioSource.Open("music.flac")).Throws<NotSupportedException>();

    [Test]
    public async Task AppliesVolume()
    {
        using AudioSource source = AudioSource.Open(Assets.GetPath(Assets.Stereo), 0);
        float[] buffer = new float[1000];

        await Assert.That(source.Read(buffer)).IsEqualTo(buffer.Length);
        await Assert.That(buffer.AsSpan().ContainsAnyExcept(0f)).IsFalse();
    }

    [Test]
    public async Task ClampsSeekPosition()
    {
        using AudioSource source = AudioSource.Open(Assets.GetPath(Assets.Stereo));

        source.Seek(TimeSpan.FromHours(1));
        await Assert.That(source.TotalTime - source.CurrentTime).IsLessThan(TimeSpan.FromMilliseconds(1));

        source.Seek(TimeSpan.FromSeconds(-5));
        await Assert.That(source.CurrentTime).IsEqualTo(TimeSpan.Zero);
    }

    [Test]
    [Arguments("a.ogg --start 1:30 --volume 50", 0)]
    [Arguments("--list-devices", 0)]
    [Arguments("", 1)]
    [Arguments("a.ogg --start abc", 1)]
    [Arguments("a.ogg --volume 101", 1)]
    public async Task ValidatesCommandLine(string commandLine, int errorCount) =>
        await Assert.That(Program.CreateCommand().Parse(commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Errors.Count).IsEqualTo(errorCount);

    private static async Task AssertDecodes(string name)
    {
        using AudioSource source = AudioSource.Open(Assets.GetPath(name));
        float[] buffer = new float[4096];

        await Assert.That(source.WaveFormat.SampleRate).IsEqualTo(44100);
        await Assert.That(source.WaveFormat.Channels).IsEqualTo(2);
        await Assert.That(source.Read(buffer)).IsGreaterThan(0);
        await Assert.That(source.MoveToNextStream()).IsFalse();
    }
}
