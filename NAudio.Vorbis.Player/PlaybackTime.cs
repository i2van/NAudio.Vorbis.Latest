using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace NAudio.Vorbis.Player;

internal static partial class PlaybackTime
{
    public static bool TryParse(string text, out TimeSpan time)
    {
        time = default;

        Match match = TimeRegex.Match(text);
        if (!match.Success)
        {
            return false;
        }

        time = TimeSpan.FromSeconds(GetValue("hours") * 3600 + GetValue("minutes") * 60 + GetValue("seconds"));

        return true;

        double GetValue(string name) =>
            match.Groups[name] is { Success: true } group
                ? double.Parse(group.ValueSpan, CultureInfo.InvariantCulture)
                : 0;
    }

    public static string Format(TimeSpan time) =>
        time.ToString(time.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture);

    // [[hours:]minutes:]seconds[.fraction]; only the leading part may exceed 59
    [GeneratedRegex(
        """
        ^(?:
            (?<hours>[0-9]{1,2}):(?<minutes>[0-5]?[0-9]):(?<seconds>[0-5]?[0-9](?:\.[0-9]+)?)
          | (?<minutes>[0-9]{1,4}):(?<seconds>[0-5]?[0-9](?:\.[0-9]+)?)
          | (?<seconds>[0-9]{1,6}(?:\.[0-9]+)?)
        )\z
        """,
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex TimeRegex { get; }
}
