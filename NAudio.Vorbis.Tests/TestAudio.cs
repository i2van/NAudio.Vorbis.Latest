using System;
using System.IO;
using System.Threading.Tasks;

namespace NAudio.Vorbis.Tests;

internal static class TestAudio
{
    public const string Stereo = "sine-stereo.ogg";
    public const string Mono = "sine-mono.ogg";

    /// <summary>
    /// The stated length of the file is less than what it decodes to.
    /// </summary>
    public const string ShortGranule = "short-granule.ogg";

    public static string GetPath(string name) => Path.Combine(AppContext.BaseDirectory, "TestFiles", name);

    public static VorbisWaveReader Open(string name) => new(GetPath(name));

    public static FileStream OpenStream(string name) => File.OpenRead(GetPath(name));

    public static VorbisWaveReader OpenForwardOnly(string name) => new(new ForwardOnlyStream(OpenStream(name)), true);

    public static byte[] ReadToEnd(VorbisWaveReader reader, int bufferSize = 16384)
    {
        using MemoryStream data = new();
        byte[] buffer = new byte[bufferSize];

        for (int read; (read = reader.Read(buffer)) > 0;)
        {
            data.Write(buffer, 0, read);
        }

        return data.ToArray();
    }

    /// <summary>
    /// Fails instead of hanging the test run if the decoder is stuck.
    /// </summary>
    public static Task<T> RunBounded<T>(Func<T> work) => Task.Run(work).WaitAsync(TimeSpan.FromSeconds(30));

    /// <summary>
    /// A non-seekable view of a stream, like a network stream or a pipe.
    /// </summary>
    private sealed class ForwardOnlyStream(Stream inner) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
