namespace FolDir.Mac.Core;

/// <summary>macOS の画面機能を必要とする処理。Core の外で実装し、スレッドセーフであること。</summary>
public interface ISystemServices
{
    /// <summary>ゴミ箱に入れて移動先を返す。失敗は <see cref="IOException"/>。</summary>
    string MoveToTrash(string path);
    /// <summary>ローカライズされた表示名（".app" は除去済み）。</summary>
    string DisplayName(string path);
    /// <summary>拡張子に対するローカライズされた種類名。"" は「ファイル」。</summary>
    string KindLabel(string extension);
    bool IsPackageExtension(string extension);
}

public static class SystemServices
{
    private static volatile ISystemServices _current = new Fallback();

    public static ISystemServices Current
    {
        get => _current;
        set
        {
            _current = value ?? throw new ArgumentNullException(nameof(value));
            Kinds.Reset();
        }
    }

    private sealed class Fallback : ISystemServices
    {
        public string MoveToTrash(string path) => throw new NotSupportedException("ゴミ箱は利用できません。");

        public string DisplayName(string path)
        {
            var name = System.IO.Path.GetFileName(path);
            return name.EndsWith(".app", StringComparison.Ordinal) ? name[..^4] : name;
        }

        public string KindLabel(string extension) =>
            extension.Length == 0 ? "ファイル" : extension.ToUpperInvariant() + " ファイル";

        public bool IsPackageExtension(string extension) => extension is
            "app" or "bundle" or "framework" or "plugin" or "kext" or "pkg" or "mpkg" or "prefpane" or "qlgenerator"
            or "mdimporter" or "xpc" or "appex" or "rtfd" or "xcodeproj" or "xcworkspace" or "playground"
            or "photoslibrary" or "musiclibrary" or "tvlibrary" or "pages" or "numbers" or "key";
    }
}
