using ExploreMac.App.Controls;
using ExploreMac.Core;

namespace ExploreMac.App.Services;

/// <summary>場所の名前と印。ホーム画面は実在しないパス "home:" で表す。</summary>
internal static class Places
{
    public const string HomePage = "home:";
    public static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static readonly string Library = Path.Combine(Home, "Library");
    public static readonly string TrashPath = Path.Combine(Home, ".Trash");

    private static readonly Dictionary<string, string> GlyphByPath = new()
    {
        [Home] = Glyphs.User,
        [Path.Combine(Home, "Desktop")] = Glyphs.Desktop,
        [Path.Combine(Home, "Documents")] = Glyphs.Document,
        [Path.Combine(Home, "Downloads")] = Glyphs.Download,
        [Path.Combine(Home, "Pictures")] = Glyphs.Picture,
        [Path.Combine(Home, "Music")] = Glyphs.Music,
        [Path.Combine(Home, "Movies")] = Glyphs.Movie,
        ["/Applications"] = Glyphs.Apps,
        [Path.Combine(Home, "Applications")] = Glyphs.Apps,
    };

    private static readonly string HomeParent = Path.GetDirectoryName(Home) ?? "/";

    public static string? SpecialGlyph(string path) => GlyphByPath.GetValueOrDefault(path);

    /// <summary>描画のたびに呼ばれるため、特別なフォルダがありえない場所ではパスを組み立てない。</summary>
    public static string? SpecialGlyph(FileItem item) =>
        item.Directory == Home || item.Directory == "/" || item.Directory == HomeParent ? SpecialGlyph(item.Path) : null;

    public static string Name(string location) => location switch
    {
        HomePage => "ホーム",
        _ when location == TrashPath => "ゴミ箱",
        _ when Path.GetDirectoryName(location) is { } parent && !FolderLoader.HasLocalizedNames(parent) => Path.GetFileName(location),
        _ => Localized(location),
    };

    // 表示名の問い合わせは、起動して最初の 1 回に 0.1 秒ほどかかる。前回の名前ですぐに表示し、後で裏で確かめる。
    private static string Localized(string location)
    {
        var names = Settings.Data.Names;
        if (names.TryGetValue(location, out var known)) return known;
        return names[location] = SystemServices.Current.DisplayName(location);
    }

    /// <summary>覚えている表示名を確かめる。変わっていたら（Mac の言語を変えたときなど）直して true を返す。</summary>
    public static async Task<bool> VerifyNames()
    {
        var known = Settings.Data.Names.ToArray();
        var actual = await Task.Run(() => known.Select(p => SystemServices.Current.DisplayName(p.Key)).ToArray());
        var changed = false;
        for (var i = 0; i < known.Length; i++)
        {
            if (actual[i] == known[i].Value) continue;
            Settings.Data.Names[known[i].Key] = actual[i];
            changed = true;
        }
        return changed;
    }

    public static string? Parent(string location) =>
        location is HomePage ? null : location == "/" ? HomePage : Path.GetDirectoryName(location) ?? HomePage;

    /// <summary>入力された文字列を絶対パスにする。~ と file:// と引用符を受け付ける。</summary>
    public static string Normalize(string input, string current)
    {
        var text = input.Trim().Trim('"', '\'');
        if (text.StartsWith("file://", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(text, UriKind.Absolute, out var uri)) text = uri.LocalPath;
        if (text == "~" || text.StartsWith("~/", StringComparison.Ordinal)) text = Home + text[1..];
        if (!text.StartsWith('/')) text = Path.Combine(current == HomePage ? Home : current, text);
        var full = Path.GetFullPath(text);
        return full.Length > 1 ? full.TrimEnd('/') : full;
    }
}
