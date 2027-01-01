using System.IO;
using System.Threading.Tasks;

namespace NAudio.Vorbis.Tests;

/// <summary>
/// Reading more than is left used to make NVorbis loop forever, see naudio/Vorbis#16.
/// </summary>
public class OverReadRegressionTests
{
    [Test]
    [Arguments(TestAudio.Stereo)]
    [Arguments(TestAudio.Mono)]
    [Arguments(TestAudio.ShortGranule)]
    public async Task CopyToReadsExactlyTheStatedLength(string file)
    {
        using VorbisWaveReader reader = TestAudio.Open(file);
        using MemoryStream destination = new();

        await TestAudio.RunBounded(() => { reader.CopyTo(destination); return true; });

        await Assert.That(destination.Length).IsEqualTo(reader.Length);
    }

    [Test]
    [Arguments(TestAudio.Stereo)]
    [Arguments(TestAudio.Mono)]
    [Arguments(TestAudio.ShortGranule)]
    public async Task ReadsWithABufferLargerThanTheWholeStream(string file)
    {
        using VorbisWaveReader reader = TestAudio.Open(file);

        byte[] data = await TestAudio.RunBounded(() => TestAudio.ReadToEnd(reader, (int)reader.Length * 2));

        await Assert.That(data.Length).IsEqualTo((int)reader.Length);
    }

    [Test]
    public async Task ReadsOnAfterSeekingNearTheEnd()
    {
        using VorbisWaveReader reader = TestAudio.Open(TestAudio.Stereo);

        for (int i = 1; i <= 4; i++)
        {
            reader.Position = reader.Length - reader.WaveFormat.BlockAlign * 64 * i;
            byte[] data = await TestAudio.RunBounded(() => TestAudio.ReadToEnd(reader, 262144));

            await Assert.That(data.Length).IsGreaterThan(0);
            await Assert.That(reader.Position).IsLessThanOrEqualTo(reader.Length);
        }
    }
}
