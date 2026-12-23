using System.Text;

namespace FolDir.Core;

/// <summary>文字コードの分からないファイルを、文字として読めるかどうか試す。</summary>
public static class TextDecoder
{
    public static Encoding ShiftJis { get; } = CodePagesEncodingProvider.Instance.GetEncoding(932)!;
    private static readonly Encoding StrictShiftJis =
        CodePagesEncodingProvider.Instance.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)!;

    /// <summary>先頭の <paramref name="maxBytes"/> バイトを読む。文字のファイルでなければ null。</summary>
    public static string? ReadStart(string path, int maxBytes = 1 << 16)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var buffer = new byte[maxBytes];
        int length = stream.ReadAtLeast(buffer, maxBytes, throwOnEndOfStream: false);
        return Decode(buffer.AsSpan(0, length), truncated: length < stream.Length);
    }

    public static string? Decode(ReadOnlySpan<byte> bytes, bool truncated = false)
    {
        if (bytes.StartsWith<byte>([0xFF, 0xFE])) return Encoding.Unicode.GetString(bytes[2..]);
        if (bytes.StartsWith<byte>([0xFE, 0xFF])) return Encoding.BigEndianUnicode.GetString(bytes[2..]);
        if (bytes.StartsWith<byte>([0xEF, 0xBB, 0xBF])) bytes = bytes[3..];
        // 画像や実行ファイルには、たいてい 0 が含まれる。
        if (bytes.Contains((byte)0)) return null;
        // 途中で切ったときは、最後の 1 文字が欠けていることがある。
        for (int cut = 0; cut <= (truncated ? 3 : 0) && cut <= bytes.Length; cut++)
        {
            if (System.Text.Unicode.Utf8.IsValid(bytes[..^cut])) return Encoding.UTF8.GetString(bytes[..^cut]);
        }
        for (int cut = 0; cut <= (truncated ? 1 : 0) && cut <= bytes.Length; cut++)
        {
            try
            {
                string text = StrictShiftJis.GetString(bytes[..^cut]);
                // どの文字にも読めてしまう短いバイナリもあるので、制御文字があれば文字のファイルとはみなさない。
                return text.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t' or '\f')) ? null : text;
            }
            catch (DecoderFallbackException)
            {
            }
        }
        return null;
    }
}
