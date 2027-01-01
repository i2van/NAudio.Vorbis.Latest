using System;
using System.CommandLine;
using System.Threading;

namespace NAudio.Vorbis.Player;

internal static class Program
{
    private const int Success = 0;
    private const int Failure = 1;
    private const int Cancelled = 130;

    public static int Main(string[] args) => CreateCommand().Parse(args).Invoke();

    internal static RootCommand CreateCommand()
    {
        Argument<string[]> files = new("files")
        {
            Description = $"Files to play ({string.Join(", ", AudioSource.SupportedExtensions)})",
            Arity = ArgumentArity.ZeroOrMore
        };

        Option<int> volume = new("--volume", "-v")
        {
            Description = "Volume in percent, 0-100",
            DefaultValueFactory = delegate { return 100; }
        };
        volume.Validators.Add(static result =>
        {
            if (result.GetValueOrDefault<int>() is < 0 or > 100)
            {
                result.AddError("Volume must be between 0 and 100.");
            }
        });

        Option<TimeSpan> start = new("--start", "-s")
        {
            Description = "Start position in each file: [[hours:]minutes:]seconds",
            CustomParser = static result =>
            {
                string text = result.Tokens[0].Value;
                if (!PlaybackTime.TryParse(text, out TimeSpan time))
                {
                    result.AddError($"Invalid start position '{text}'. Expected [[hours:]minutes:]seconds, for example 1:30.");
                }

                return time;
            }
        };

        Option<int> device = new("--device", "-d")
        {
            Description = "Output device number, see --list-devices; -1 is the default device",
            DefaultValueFactory = delegate { return -1; }
        };

        Option<bool> listDevices = new("--list-devices", "-l")
        {
            Description = "List output devices and exit"
        };

        RootCommand command = new("Plays Ogg Vorbis, WAV, AIFF and MP3 files.")
        {
            files,
            volume,
            start,
            device,
            listDevices
        };

        command.Validators.Add(result =>
        {
            if (!result.GetValue(listDevices) && result.GetValue(files) is not { Length: > 0 })
            {
                result.AddError("Specify at least one file to play.");
            }
        });

        command.SetAction(parseResult =>
        {
            if (!OperatingSystem.IsWindows())
            {
                Console.Error.WriteLine("Playback is only supported on Windows.");
                return Failure;
            }

            if (parseResult.GetValue(listDevices))
            {
                ConsolePlayer.ListDevices();
                return Success;
            }

            using CancellationTokenSource cancellation = new();
            ConsoleCancelEventHandler cancel = (_, e) =>
            {
                e.Cancel = true;
                cancellation.Cancel();
            };

            Console.CancelKeyPress += cancel;
            try
            {
                PlayerOptions options = new(
                    parseResult.GetValue(files) ?? [],
                    parseResult.GetValue(volume) / 100f,
                    parseResult.GetValue(start),
                    parseResult.GetValue(device));

                return new ConsolePlayer(options, cancellation.Token).Play() ? Success : Failure;
            }
            catch (OperationCanceledException)
            {
                return Cancelled;
            }
            finally
            {
                Console.CancelKeyPress -= cancel;
            }
        });

        return command;
    }
}
