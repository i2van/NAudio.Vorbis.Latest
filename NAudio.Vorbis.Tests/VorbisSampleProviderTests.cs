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

    [Test]
    public async Task RaisesEndOfStreamOnce()
    {
        using VorbisSampleProvider provider = new(File.OpenRead(Assets.GetPath(Assets.Mono)), true);
        int endings = 0;
        provider.EndOfStream += delegate { endings++; };
        float[] buffer = new float[4096];

        while (provider.Read(buffer.AsSpan()) > 0)
        {
        }

        await Assert.That(provider.Read(buffer.AsSpan())).IsEqualTo(0);
        await Assert.That(endings).IsEqualTo(1);
    }
}
