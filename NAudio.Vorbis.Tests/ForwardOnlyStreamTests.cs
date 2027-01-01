using System;
using System.Threading.Tasks;

namespace NAudio.Vorbis.Tests;

public class ForwardOnlyStreamTests
{
    [Test]
    [Arguments(TestAudio.Stereo)]
    [Arguments(TestAudio.Mono)]
    public async Task DecodesTheSameAudioAsASeekableSource(string file)
    {
        using VorbisWaveReader seekable = TestAudio.Open(file);
        using VorbisWaveReader forwardOnly = TestAudio.OpenForwardOnly(file);

        await Assert.That(TestAudio.ReadToEnd(forwardOnly).AsSpan().SequenceEqual(TestAudio.ReadToEnd(seekable))).IsTrue();
    }

    [Test]
    public async Task RefusesToSeek()
    {
        using VorbisWaveReader reader = TestAudio.OpenForwardOnly(TestAudio.Mono);

        await Assert.That(reader.WaveFormat.SampleRate).IsEqualTo(22050);
        await Assert.That(() => reader.Position = 0).Throws<InvalidOperationException>();
    }
}
