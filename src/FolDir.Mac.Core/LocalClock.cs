namespace FolDir.Mac.Core;

/// <summary>
/// この Mac の時間帯での日時。.NET の TimeZoneInfo は、日本語環境では最初の 1 回に 0.1 秒以上かかり
/// 起動直後の描画を止めるため、OS の localtime を直接使う。
/// </summary>
public static unsafe class LocalClock
{
    static LocalClock() => LibSystem.ReadTimeZone();

    /// <summary>"2026/12/22 21:57" の形。表せない日時は空文字列。</summary>
    public static string Minute(double unixSeconds)
    {
        if (!(unixSeconds is > 0 and < 253402300800)) return "";
        var seconds = (long)unixSeconds;
        BrokenTime t;
        if (LibSystem.LocalTime(&seconds, &t) == null) return "";
        return string.Create(16, t, static (text, t) =>
        {
            Put(text, 0, 4, t.Year + 1900);
            text[4] = '/';
            Put(text, 5, 2, t.Month + 1);
            text[7] = '/';
            Put(text, 8, 2, t.Day);
            text[10] = ' ';
            Put(text, 11, 2, t.Hour);
            text[13] = ':';
            Put(text, 14, 2, t.Minute);
        });
    }

    private static void Put(Span<char> text, int start, int digits, int value)
    {
        for (var i = start + digits - 1; i >= start; i--) { text[i] = (char)('0' + value % 10); value /= 10; }
    }
}
