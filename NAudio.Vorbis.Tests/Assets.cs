using System;
using System.IO;

namespace NAudio.Vorbis.Tests;

internal static class Assets
{
    public const string Stereo = "stereo.ogg";
    public const string Mono = "mono.ogg";

    public static string GetPath(string name) => Path.Combine(AppContext.BaseDirectory, "Assets", name);

    /// <summary>
    /// Concatenated Ogg files form a valid chained file with a stream per source file.
    /// </summary>
    public static MemoryStream OpenChained() =>
        new([.. File.ReadAllBytes(GetPath(Stereo)), .. File.ReadAllBytes(GetPath(Mono))]);
}
