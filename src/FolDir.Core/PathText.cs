using System.Globalization;

namespace FolDir.Core;

public readonly record struct PathSegment(string Name, string Path);

public static class PathText
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB", "PB"];

    public static string Size(long bytes)
    {
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        string format = unit == 0 || value >= 100 ? "N0" : "0.#";
        return $"{value.ToString(format, CultureInfo.CurrentCulture)} {Units[unit]}";
    }

    public static string Date(DateTime utc) =>
        utc.Year <= 1601 ? "" : utc.ToLocalTime().ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture);

    /// <summary>"C:\a\b" を C:\ → a → b に分ける。UNC では \\server\share が先頭になる。</summary>
    public static List<PathSegment> Segments(string path)
    {
        var result = new List<PathSegment>();
        string root = Path.GetPathRoot(path) ?? "";
        if (root.Length > 0) result.Add(new(root.Length > 3 ? root : root.TrimEnd('\\'), root));
        string current = root;
        foreach (var part in path[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Join(current, part);
            result.Add(new(part, current));
        }
        return result;
    }

    public static string DisplayName(string path)
    {
        string trimmed = Path.TrimEndingDirectorySeparator(path);
        string name = Path.GetFileName(trimmed);
        return name.Length > 0 ? name : trimmed.TrimEnd('\\');
    }

    /// <summary>問題があれば利用者向けのメッセージ、なければ null。</summary>
    public static string? ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "名前を入力してください。";
        if (name.AsSpan().ContainsAny("\\/:*?\"<>|")) return "名前に次の文字は使えません: \\ / : * ? \" < > |";
        if (name.EndsWith('.') || name.EndsWith(' ')) return "名前の末尾にピリオドや空白は使えません。";
        return null;
    }

    /// <summary>既存の項目と重ならない名前を作る。例: "新しいフォルダー (2)"</summary>
    public static string UniqueName(string directory, string baseName, string extension = "")
    {
        string name = baseName + extension;
        for (int i = 2; Path.Exists(Path.Join(directory, name)); i++) name = $"{baseName} ({i}){extension}";
        return name;
    }
}
