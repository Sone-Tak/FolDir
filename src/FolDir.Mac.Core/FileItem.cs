namespace FolDir.Mac.Core;

/// <summary>フォルダ内の 1 項目。数十万件を保持するので小さく保つ。</summary>
public sealed class FileItem
{
    [Flags]
    private enum Bits : byte { None = 0, Directory = 1, Package = 2, Symlink = 4, Hidden = 8 }

    private Bits _bits;
    internal string? LocalizedNameValue;

    public string Name { get; init; } = "";
    /// <summary>親フォルダ。同じ一覧の項目は同一インスタンスを共有する。</summary>
    public string Directory { get; init; } = "";
    public string? LocalizedName { get => LocalizedNameValue; init => LocalizedNameValue = value; }
    /// <summary>小文字の拡張子（ドットなし）。</summary>
    public string Extension { get; init; } = "";
    public long Size { get; init; }
    public double Modified { get; init; }
    public double Created { get; init; }
    public ulong FileId { get; init; }
    public bool IsDirectory { get => Has(Bits.Directory); init => Set(Bits.Directory, value); }
    public bool IsPackage { get => Has(Bits.Package); init => Set(Bits.Package, value); }
    public bool IsSymlink { get => Has(Bits.Symlink); init => Set(Bits.Symlink, value); }
    public bool IsHidden { get => Has(Bits.Hidden); init => Set(Bits.Hidden, value); }
    /// <summary>一覧内の名前順の順位。以後の並べ替えは整数の比較で済む。後から増えた項目を挟めるよう、間を空けて付ける。</summary>
    public int NameRank { get; set; }

    public string Path => Directory == "/" ? "/" + Name : string.Concat(Directory, "/", Name);
    public string DisplayName => LocalizedNameValue ?? Name;
    public bool IsBrowsable => (_bits & (Bits.Directory | Bits.Package)) == Bits.Directory;

    internal FileItem Copy() => (FileItem)MemberwiseClone();

    /// <summary>名前も属性も変わっていない。</summary>
    internal bool IsSameAs(FileItem other) =>
        Modified == other.Modified && Size == other.Size && FileId == other.FileId && Created == other.Created && _bits == other._bits && Name == other.Name && Directory == other.Directory;

    private bool Has(Bits bit) => (_bits & bit) != 0;
    private void Set(Bits bit, bool on) => _bits = on ? _bits | bit : _bits & ~bit;
}

public enum SortKey { Name, Modified, Kind, Size, Created }

public readonly record struct SortOrder(SortKey Key, bool Ascending);
