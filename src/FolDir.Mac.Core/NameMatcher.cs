using System.Buffers;

namespace FolDir.Mac.Core;

/// <summary>大文字小文字・全角半角・ひらがなとカタカナ・アクセントを区別しない部分一致。ASCII は速い経路を通る。</summary>
public sealed class NameMatcher
{
    private static readonly SearchValues<char> Ascii =
        SearchValues.Create(Enumerable.Range(0, 128).Select(i => (char)i).ToArray());

    private readonly string _query; // 日本語を含むときは Fold 済み
    private readonly bool _ascii;

    public NameMatcher(string query)
    {
        _ascii = !query.AsSpan().ContainsAnyExcept(Ascii);
        _query = _ascii ? query : Fold(query);
    }

    public bool Matches(string name)
    {
        if (_query.Length == 0) return true;
        if (_ascii && !name.AsSpan().ContainsAnyExcept(Ascii))
            return name.Contains(_query, StringComparison.OrdinalIgnoreCase);

        // 互換分解で半角カナと濁点が結合される（ﾎﾟ → ポ）。
        var text = CoreFoundation.CreateNormalized(Fold(name));
        var query = CoreFoundation.CreateNormalized(_query);
        try
        {
            return CoreFoundation.StringFind(text, query, CoreFoundation.FindFlags).Location != -1;
        }
        finally
        {
            CoreFoundation.Release(text);
            CoreFoundation.Release(query);
        }
    }

    // U+FF66（ｦ）から U+FF9D（ﾝ）まで。
    private const string HalfWidth = "をぁぃぅぇぉゃゅょっーあいうえおかきくけこさしすせそたちつてとなにぬねのはひふへほまみむめもやゆよらりるれろわん";

    /// <summary>カタカナをひらがなに揃える。半角の濁点は、前の文字に付く形にする。</summary>
    internal static string Fold(string text)
    {
        static bool IsKana(char c) => c is >= 'ァ' and <= 'ヶ' or >= '\uFF66' and <= '\uFF9F';
        var at = 0;
        while (at < text.Length && !IsKana(text[at])) at++;
        if (at == text.Length) return text;
        return string.Create(text.Length, text, static (to, from) =>
        {
            for (var i = 0; i < to.Length; i++)
                to[i] = from[i] switch
                {
                    >= 'ァ' and <= 'ヶ' and var c => (char)(c - 0x60),
                    >= '\uFF66' and <= '\uFF9D' and var c => HalfWidth[c - 0xFF66],
                    '\uFF9E' => '\u3099',
                    '\uFF9F' => '\u309A',
                    var c => c,
                };
        });
    }
}
