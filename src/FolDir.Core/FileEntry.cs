namespace FolDir.Core;

/// <summary>フォルダー内の 1 項目。大量に生成されるため、表示用の文字列は持たず必要時に作る。</summary>
public sealed class FileEntry
{
    // OneDrive などの「オンラインのみ」ファイル。中身に触れるとダウンロードが始まる。
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;

    public string Name { get; }
    public string Directory { get; }
    public FileAttributes Attributes { get; private set; }
    public long Size { get; private set; }
    public DateTime ModifiedUtc { get; private set; }
    public DateTime CreatedUtc { get; private set; }

    public FileEntry(string name, string directory, FileAttributes attributes, long size, DateTime modifiedUtc, DateTime createdUtc)
    {
        Name = name;
        Directory = directory;
        Attributes = attributes;
        Size = size;
        ModifiedUtc = modifiedUtc;
        CreatedUtc = createdUtc;
    }

    public bool IsDirectory => (Attributes & FileAttributes.Directory) != 0;
    public bool IsHidden => (Attributes & FileAttributes.Hidden) != 0;
    public bool IsCloudOnly => (Attributes & (RecallOnDataAccess | FileAttributes.Offline)) != 0;
    public string FullPath => Path.Join(Directory, Name);
    public string Extension => IsDirectory ? "" : Path.GetExtension(Name);

    public bool HasSameMetadata(FileEntry other) =>
        Attributes == other.Attributes && Size == other.Size && ModifiedUtc == other.ModifiedUtc;

    public void UpdateFrom(FileEntry other)
    {
        Attributes = other.Attributes;
        Size = other.Size;
        ModifiedUtc = other.ModifiedUtc;
        CreatedUtc = other.CreatedUtc;
    }

    public override string ToString() => Name;
}
