using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;

using NAudio.Wave;

namespace NAudio.Vorbis.Player;

internal readonly record struct PlayerOptions(IReadOnlyList<string> Files, float Volume, TimeSpan Start, int Device);

[SupportedOSPlatform("windows")]
internal sealed class ConsolePlayer(PlayerOptions options, CancellationToken cancellationToken)
{
    private enum PlaybackResult
    {
        Completed,
        NextFile,
        Quit
    }

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan SeekStep = TimeSpan.FromSeconds(5);

    /// <returns><see langword="true"/> if every file was played without errors, otherwise <see langword="false"/>.</returns>
    public bool Play()
    {
        bool succeeded = true;

        if (!Console.IsInputRedirected)
        {
            Console.WriteLine("Space: pause, Left/Right: seek, N: next file, Q: quit");
        }

        foreach (string file in options.Files)
        {
            try
            {
                if (PlayFile(file) == PlaybackResult.Quit)
                {
                    break;
                }
            }
            // The decoders and the output device throw unrelated exception types; a bad file must not stop the rest.
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Console.Error.WriteLine($"{file}: {ex.Message}");
                succeeded = false;
            }
        }

        return succeeded;
    }

    public static void ListDevices()
    {
        for (int device = 0; device < WaveOut.DeviceCount; device++)
        {
            Console.WriteLine($"{device}: {WaveOut.GetCapabilities(device).ProductName}");
        }
    }

    private PlaybackResult PlayFile(string file)
    {
        using AudioSource source = AudioSource.Open(file, options.Volume);

        if (options.Start > TimeSpan.Zero)
        {
            source.Seek(options.Start);
        }

        PlaybackResult result;
        do
        {
            WaveFormat format = source.WaveFormat;
            Console.WriteLine($"{Path.GetFileName(file)}: {format.SampleRate} Hz, {format.Channels} ch, {PlaybackTime.Format(source.TotalTime)}");

            result = PlayStream(source);
        }
        while (result == PlaybackResult.Completed && source.MoveToNextStream());

        return result;
    }

    private PlaybackResult PlayStream(AudioSource source)
    {
        TaskCompletionSource<Exception?> stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

        using WaveOut output = new() { DeviceNumber = options.Device };
        output.PlaybackStopped += (_, e) => stopped.TrySetResult(e.Exception);
        output.Init(source);
        output.Play();

        try
        {
            while (!stopped.Task.Wait(PollInterval, cancellationToken))
            {
                if (HandleKeys(source, output) is { } result)
                {
                    return result;
                }

                WriteStatus(source, output);
            }

            return stopped.Task.Result is { } error
                ? throw new InvalidOperationException($"Playback failed: {error.Message}", error)
                : PlaybackResult.Completed;
        }
        finally
        {
            if (!Console.IsOutputRedirected)
            {
                Console.WriteLine();
            }
        }
    }

    private static PlaybackResult? HandleKeys(AudioSource source, WaveOut output)
    {
        while (!Console.IsInputRedirected && Console.KeyAvailable)
        {
            switch (Console.ReadKey(true).Key)
            {
                case ConsoleKey.Spacebar when output.PlaybackState == PlaybackState.Playing:
                    output.Pause();
                    break;

                case ConsoleKey.Spacebar:
                    output.Play();
                    break;

                case ConsoleKey.LeftArrow:
                    source.Seek(source.CurrentTime - SeekStep);
                    break;

                case ConsoleKey.RightArrow:
                    source.Seek(source.CurrentTime + SeekStep);
                    break;

                case ConsoleKey.N:
                    return PlaybackResult.NextFile;

                case ConsoleKey.Q or ConsoleKey.Escape:
                    return PlaybackResult.Quit;
            }
        }

        return null;
    }

    private static void WriteStatus(AudioSource source, WaveOut output)
    {
        if (!Console.IsOutputRedirected)
        {
            string state = output.PlaybackState == PlaybackState.Paused ? "[paused]" : "";
            Console.Write($"\r{PlaybackTime.Format(source.CurrentTime)} / {PlaybackTime.Format(source.TotalTime)} {state,-8}");
        }
    }
}
