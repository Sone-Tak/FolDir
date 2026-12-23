using System.Globalization;
using System.IO.Enumeration;
using System.Text;

namespace FolDir.Core;

/// <summary>大文字と小文字、全角と半角、ひらがなとカタカナを区別しない部分一致。* と ? があればワイルドカードとして扱う。</summary>
public sealed class NameMatcher(string query)
{
    private const CompareOptions Options = CompareOptions.IgnoreCase | CompareOptions.IgnoreWidth | CompareOptions.IgnoreKanaType;

    private readonly CompareInfo _compare = CultureInfo.CurrentCulture.CompareInfo;
    private readonly bool _wildcard = query.AsSpan().ContainsAny('*', '?');
    private readonly bool _ascii = Ascii.IsValid(query);

    public bool Matches(ReadOnlySpan<char> name)
    {
        if (_wildcard) return FileSystemName.MatchesSimpleExpression(query, name, ignoreCase: true);
        // 言語を考慮した比較は遅いので、英数字だけのときは使わない。
        if (_ascii && Ascii.IsValid(name)) return name.Contains(query, StringComparison.OrdinalIgnoreCase);
        return _compare.IndexOf(name, query, Options) >= 0;
    }
}
