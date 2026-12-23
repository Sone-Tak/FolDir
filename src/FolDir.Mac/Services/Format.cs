using System.Globalization;
using ExploreMac.Core;

namespace ExploreMac.App.Services;

internal static class Format
{
    private static readonly string[] Units = ["バイト", "KB", "MB", "GB", "TB", "PB"];

    /// <summary>Finder と同じ 1000 進の表記。</summary>
    public static string Size(long bytes)
    {
        double value = bytes;
        var unit = 0;
        while (value >= 999.5 && unit < Units.Length - 1) { value /= 1000; unit++; }
        return unit == 0 ? $"{bytes:N0} {Units[0]}" : value.ToString(value < 10 ? "0.0#" : value < 100 ? "0.#" : "0", CultureInfo.InvariantCulture) + " " + Units[unit];
    }

    public static string Date(double unixSeconds) => LocalClock.Minute(unixSeconds);
}
