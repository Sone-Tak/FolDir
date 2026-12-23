using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace FolDir.Mac.Core;

/// <summary>getattrlistbulk(2) で読む。1 回の呼び出しで多数の名前と属性が返る。</summary>
public static unsafe class DirectoryReader
{
    public static List<FileItem> Read(string path)
    {
        using var context = new ReadContext();
        var items = new List<FileItem>();
        context.Read(path, items, default);
        return items;
    }
}

/// <summary>読み取りバッファと拡張子の共有表。スレッドごとに 1 つ使い回す。</summary>
internal sealed unsafe class ReadContext : IDisposable
{
    private const int BufferSize = 256 * 1024;
    private const uint ReturnedAttrs = 0x80000000, Name = 0x1, ObjType = 0x8, CrTime = 0x200, ModTime = 0x400,
        Flags = 0x40000, FileIdAttr = 0x02000000, ErrorAttr = 0x20000000, DataLength = 0x200;
    private const uint HiddenFlag = 0x8000;

    private byte* _buffer = (byte*)NativeMemory.AlignedAlloc(BufferSize, 16);
    private readonly Dictionary<string, string> _extensions = new(StringComparer.Ordinal);

    public void Dispose()
    {
        NativeMemory.AlignedFree(_buffer);
        _buffer = null;
    }

    /// <summary>失敗時も、それまでに読めた項目は <paramref name="items"/> に残る。</summary>
    public void Read(string path, List<FileItem> items, CancellationToken ct, FolderWalker? walker = null)
    {
        var fd = LibSystem.Open(path, LibSystem.O_RDONLY | LibSystem.O_DIRECTORY | LibSystem.O_CLOEXEC);
        if (fd < 0) throw new ReadException(Marshal.GetLastPInvokeError(), path);
        try
        {
            var list = new AttrList
            {
                BitmapCount = 5,
                Common = ReturnedAttrs | Name | ErrorAttr | ObjType | CrTime | ModTime | Flags | FileIdAttr,
                File = DataLength,
            };
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                if (walker is { IsCancelled: true }) return;
                var count = LibSystem.GetAttrListBulk(fd, &list, _buffer, BufferSize, 0);
                if (count == 0) return;
                if (count < 0)
                {
                    var error = Marshal.GetLastPInvokeError();
                    if (error == LibSystem.EINTR) continue;
                    throw new ReadException(error, path);
                }
                var entry = _buffer;
                for (var i = 0; i < count; i++)
                {
                    var length = Unsafe.ReadUnaligned<uint>(entry);
                    if (Parse(entry, path, fd) is { } item) items.Add(item);
                    entry += length;
                }
            }
        }
        finally
        {
            LibSystem.Close(fd);
        }
    }

    private static T Take<T>(ref byte* p) where T : unmanaged
    {
        var value = Unsafe.ReadUnaligned<T>(p);
        p += sizeof(T);
        return value;
    }

    private static double Seconds(ref byte* p)
    {
        var seconds = Take<long>(ref p);
        var nanoseconds = Take<long>(ref p);
        return seconds + nanoseconds / 1e9;
    }

    // 項目は 4 バイト境界で詰まっている：返却属性の集合、エラー、以降はビット順。
    private FileItem? Parse(byte* entry, string directory, int fd)
    {
        var p = entry + 4;
        var common = Unsafe.ReadUnaligned<uint>(p);
        var fileAttrs = Unsafe.ReadUnaligned<uint>(p + 12);
        p += 20;

        if ((common & ErrorAttr) != 0) p += 4;
        if ((common & Name) == 0) return null;
        var nameStart = p + Unsafe.ReadUnaligned<int>(p);
        var nameLength = Math.Max(0, (int)Unsafe.ReadUnaligned<uint>(p + 4) - 1);
        var nameBytes = new ReadOnlySpan<byte>(nameStart, nameLength);
        p += 8;

        var type = (common & ObjType) != 0 ? Take<uint>(ref p) : 0;
        var created = (common & CrTime) != 0 ? Seconds(ref p) : 0;
        var modified = (common & ModTime) != 0 ? Seconds(ref p) : 0;
        var flags = (common & Flags) != 0 ? Take<uint>(ref p) : 0;
        var fileId = (common & FileIdAttr) != 0 ? Take<ulong>(ref p) : 0;
        var size = (fileAttrs & DataLength) != 0 ? Take<long>(ref p) : 0;

        var isDirectory = type == 2; // VDIR
        var isSymlink = type == 5;   // VLNK
        if (isSymlink && LibSystem.TryStatAt(fd, nameStart, out var st)) isDirectory = st.IsDirectory;
        var extension = ExtensionOf(nameBytes);
        return new FileItem
        {
            // 不正な UTF-8 は U+FFFD に置き換わる。
            Name = Encoding.UTF8.GetString(nameBytes),
            Directory = directory,
            Extension = extension,
            Size = size,
            Modified = modified,
            Created = created,
            FileId = fileId,
            IsDirectory = isDirectory,
            IsPackage = isDirectory && Kinds.IsPackage(extension),
            IsSymlink = isSymlink,
            IsHidden = (nameLength > 0 && nameBytes[0] == '.') || (flags & HiddenFlag) != 0,
        };
    }

    private string ExtensionOf(ReadOnlySpan<byte> name)
    {
        var dot = name.LastIndexOf((byte)'.');
        if (dot <= 0 || dot >= name.Length - 1 || name.Length - dot > 16) return "";
        var tail = name[(dot + 1)..];
        if (tail.Contains((byte)' ')) return "";
        Span<char> chars = stackalloc char[16];
        var length = Encoding.UTF8.GetChars(tail, chars);
        for (var i = 0; i < length; i++) chars[i] = char.ToLowerInvariant(chars[i]);
        ReadOnlySpan<char> key = chars[..length];
        var lookup = _extensions.GetAlternateLookup<ReadOnlySpan<char>>();
        if (lookup.TryGetValue(key, out var shared)) return shared;
        var made = key.ToString();
        _extensions[made] = made;
        return made;
    }
}
