using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ExploreMac.Core;

[StructLayout(LayoutKind.Sequential)]
internal struct CFRange
{
    public nint Location;
    public nint Length;
}

internal static unsafe partial class CoreFoundation
{
    private const string Lib = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    // CaseInsensitive | Nonliteral（正準等価）| DiacriticInsensitive
    public const nuint FindFlags = 1 | 16 | 128;
    public const nint NormalizationFormKC = 3;
    public const uint EncodingUtf8 = 0x08000100;

    [LibraryImport(Lib, EntryPoint = "CFRelease")]
    public static partial void Release(nint handle);

    [LibraryImport(Lib, EntryPoint = "CFStringCreateMutable")]
    public static partial nint StringCreateMutable(nint allocator, nint maxLength);

    [LibraryImport(Lib, EntryPoint = "CFStringAppendCharacters")]
    public static partial void StringAppendCharacters(nint text, char* characters, nint length);

    [LibraryImport(Lib, EntryPoint = "CFStringNormalize")]
    public static partial void StringNormalize(nint text, nint form);

    [LibraryImport(Lib, EntryPoint = "CFStringFind")]
    public static partial CFRange StringFind(nint text, nint toFind, nuint options);

    [LibraryImport(Lib, EntryPoint = "CFStringCreateWithCString", StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint StringCreate(nint allocator, string text, uint encoding);

    [LibraryImport(Lib, EntryPoint = "CFArrayCreate")]
    public static partial nint ArrayCreate(nint allocator, nint* values, nint count, nint callbacks);

    public static nint ArrayTypeCallbacks =>
        NativeLibrary.GetExport(NativeLibrary.Load(Lib), "kCFTypeArrayCallBacks");

    /// <summary>NFKC 正規化した CFString を作る。呼び出し側で解放する。</summary>
    public static nint CreateNormalized(string text)
    {
        var result = StringCreateMutable(0, 0);
        fixed (char* p = text) StringAppendCharacters(result, p, text.Length);
        StringNormalize(result, NormalizationFormKC);
        return result;
    }
}

internal static unsafe partial class CoreServices
{
    private const string Lib = "/System/Library/Frameworks/CoreServices.framework/CoreServices";

    // ComposeInsensitive | WidthInsensitive | CaseInsensitive | PunctuationSignificant | DigitsOverride | DigitsAsNumber
    public const uint CollateOptions = (1 << 1) | (1 << 2) | (1 << 3) | (1 << 15) | (1 << 16) | (1 << 17);

    [LibraryImport(Lib)]
    public static partial int UCCreateCollator(nint locale, uint variant, uint options, nint* collator);

    [LibraryImport(Lib)]
    public static partial int UCDisposeCollator(nint* collator);

    [LibraryImport(Lib)]
    public static partial int UCGetCollationKey(
        nint collator, char* text, nuint length, nuint maxKeyLength, nuint* keyLength, uint* key);

    [LibraryImport(Lib)]
    [SuppressGCTransition]
    public static partial int UCCompareCollationKeys(
        uint* key1, nuint length1, uint* key2, nuint length2, byte* equivalent, int* order);

    public const ulong SinceNow = ulong.MaxValue;
    public const uint NoDefer = 2, WatchRoot = 4;
    public const uint MustScanSubDirs = 1, RootChanged = 0x20;

    [StructLayout(LayoutKind.Sequential)]
    public struct StreamContext
    {
        public nint Version;
        public nint Info;
        public nint Retain;
        public nint Release;
        public nint CopyDescription;
    }

    [LibraryImport(Lib)]
    public static partial nint FSEventStreamCreate(
        nint allocator,
        delegate* unmanaged[Cdecl]<nint, nint, nuint, byte**, uint*, ulong*, void> callback,
        StreamContext* context, nint paths, ulong since, double latency, uint flags);

    [LibraryImport(Lib)]
    public static partial void FSEventStreamSetDispatchQueue(nint stream, nint queue);

    [LibraryImport(Lib)]
    public static partial byte FSEventStreamStart(nint stream);

    [LibraryImport(Lib)]
    public static partial void FSEventStreamStop(nint stream);

    [LibraryImport(Lib)]
    public static partial void FSEventStreamInvalidate(nint stream);

    [LibraryImport(Lib)]
    public static partial void FSEventStreamRelease(nint stream);
}

internal static unsafe partial class Dispatch
{
    private const string Lib = "/usr/lib/libSystem.B.dylib";

    [LibraryImport(Lib, EntryPoint = "dispatch_queue_create", StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint QueueCreate(string label, nint attributes);

    [LibraryImport(Lib, EntryPoint = "dispatch_async_f")]
    public static partial void Async(nint queue, nint context, delegate* unmanaged[Cdecl]<nint, void> work);

    [LibraryImport(Lib, EntryPoint = "dispatch_release")]
    public static partial void Release(nint queue);
}
