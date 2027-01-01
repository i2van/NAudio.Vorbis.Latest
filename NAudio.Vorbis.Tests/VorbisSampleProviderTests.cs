using System;
using System.IO;
using System.Threading.Tasks;

namespace NAudio.Vorbis.Tests;

public class VorbisSampleProviderTests
{
    [Test]
    public async Task AdvancesToNextStreamWhenRequested()
    {
        using VorbisSampleProvider provider = new(Assets.OpenChained(), true);
        int formatChanges = 0;
        provider.EndOfStream += static (_, e) => e.AdvanceToNextStream = true;
        provider.WaveFormatChange += delegate { formatChanges++; };
        float[] buffer = new float[4096];

        // 0 is returned when the format changes, so that the caller can reconfigure its output
        while (provider.Read(buffer.AsSpan()) > 0)
        {
        }

        await Assert.That(formatChanges).IsEqualTo(1);
        await Assert.That(provider.WaveFormat.SampleRate).IsEqualTo(22050);
        await Assert.That(provider.Read(buffer.AsSpan())).IsGreaterThan(0);
    }

    /// <summary>
    /// The decoder does not report the end of a stream which has more audio than it states.
    /// </summary>
    [Test]
    [Arguments(Assets.Mono, 1)]
    [Arguments(Assets.Stereo, 0)]
    public async Task AdvancesFromStreamWithUnderstatedLength(string next, int expectedFormatChanges)
    {
        using VorbisSampleProvider provider = new(new MemoryStream(
            [.. File.ReadAllBytes(TestAudio.GetPath(TestAudio.ShortGranule)), .. File.ReadAllBytes(Assets.GetPath(next))]), true);
        int formatChanges = 0;
        int endings = 0;
        provider.EndOfStream += (_, e) => { endings++; e.AdvanceToNextStream = true; };
        provider.WaveFormatChange += delegate { formatChanges++; };
        float[] buffer = new float[4096];

        await TestAudio.RunBounded(() =>
        {
            // 0 is returned once for the format change
            for (int zeros = 0; zeros <= expectedFormatChanges;)
            {
                zeros += provider.Read(buffer.AsSpan()) == 0 ? 1 : 0;
            }

            return true;
        });

        await Assert.That(formatChanges).IsEqualTo(expectedFormatChanges);
        await Assert.That(endings).IsEqualTo(2);
        await Assert.That(provider.Read(buffer.AsSpan())).IsEqualTo(0);
    }

    [Test]
    [Arguments(TestAudio.Mono)]
    [Arguments(TestAudio.ShortGranule)]
    public async Task ReadsNothingAfterTheLastStreamIsRemoved(string file)
    {
        using VorbisSampleProvider provider = new(TestAudio.OpenStream(file), true);
        provider.EndOfStream += static (_, e) => { e.AdvanceToNextStream = true; e.KeepStream = false; };
        float[] buffer = new float[4096];

        while (provider.Read(buffer.AsSpan()) > 0)
        {
        }

        await Assert.That(provider.Read(buffer.AsSpan())).IsEqualTo(0);
        await Assert.That(provider.StreamCount).IsEqualTo(0);
    }

    [Test]
    [Arguments(1)]
    [Arguments(3)]
    [Arguments(1023)]
    public async Task AcceptsABufferThatIsNotAWholeNumberOfFrames(int length)
    {
        using VorbisSampleProvider provider = new(TestAudio.OpenStream(TestAudio.Stereo), true);

        int read = provider.Read(new float[length].AsSpan());

        await Assert.That(read % provider.WaveFormat.Channels).IsEqualTo(0);
        await Assert.That(read).IsLessThanOrEqualTo(length);
    }

    [Test]
    public async Task SeekReturnsThePositionItReached()
    {
        using VorbisSampleProvider provider = new(TestAudio.OpenStream(TestAudio.Stereo), true);

        long reached = provider.Seek(provider.Length / 2);

        await Assert.That(reached).IsEqualTo(provider.SamplePosition);
    }

    [Test]
    [Arguments(TestAudio.Mono, false)]
    [Arguments(TestAudio.ShortGranule, false)]
    [Arguments(TestAudio.Mono, true)]
    [Arguments(TestAudio.ShortGranule, true)]
    public async Task RaisesEndOfStreamOnce(string file, bool advance)
    {
        using VorbisSampleProvider provider = new(TestAudio.OpenStream(file), true);
        int endings = 0;
        provider.EndOfStream += (_, e) => { endings++; e.AdvanceToNextStream = advance; };
        float[] buffer = new float[4096];

        while (provider.Read(buffer.AsSpan()) > 0)
        {
        }

        await Assert.That(provider.Read(buffer.AsSpan())).IsEqualTo(0);
        await Assert.That(endings).IsEqualTo(1);
    }
}
