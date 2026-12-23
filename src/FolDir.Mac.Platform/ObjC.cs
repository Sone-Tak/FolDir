using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

[assembly: DisableRuntimeMarshalling]

namespace ExploreMac.Platform;

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct CGPoint(double X, double Y);

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct CGSize(double Width, double Height);

[StructLayout(LayoutKind.Sequential)]
internal readonly record struct CGRect(double X, double Y, double Width, double Height);

/// <summary>Objective-C ランタイムの呼び出し。</summary>
internal static unsafe partial class ObjC
{
    private const string Lib = "/usr/lib/libobjc.A.dylib";
    private const string Frameworks = "/System/Library/Frameworks/";

    // objc_getClass は読み込み済みのフレームワークしか見つけられないので、最初に読み込む。
    static ObjC()
    {
        Load("Foundation");
        Load("AppKit");
        Load("UniformTypeIdentifiers");
    }

    internal static nint Load(string framework) =>
        NativeLibrary.Load($"{Frameworks}{framework}.framework/{framework}");

    internal static nint Class(string name)
    {
        var cls = objc_getClass(name);
        return cls != 0 ? cls : throw new InvalidOperationException($"Objective-C のクラス {name} がありません。");
    }

    internal static nint Sel(string name) => sel_registerName(name);

    /// <summary>フレームワークが公開しているオブジェクト定数（NSString * など）を読む。</summary>
    internal static nint Constant(string framework, string name) =>
        Marshal.ReadIntPtr(NativeLibrary.GetExport(Load(framework), name));

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint objc_getProtocol(string name);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint objc_allocateClassPair(nint superclass, string name, nuint extraBytes);

    [LibraryImport(Lib)]
    internal static partial void objc_registerClassPair(nint cls);

    [LibraryImport(Lib)]
    internal static partial nint object_getClass(nint obj);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial byte class_addMethod(nint cls, nint sel, nint imp, string types);

    [LibraryImport(Lib)]
    internal static partial byte class_addProtocol(nint cls, nint protocol);

    [LibraryImport(Lib)]
    internal static partial nint objc_autoreleasePoolPush();

    [LibraryImport(Lib)]
    internal static partial void objc_autoreleasePoolPop(nint pool);

    [LibraryImport(Lib, EntryPoint = "objc_retain")]
    internal static partial nint Retain(nint obj);

    [LibraryImport(Lib, EntryPoint = "objc_release")]
    internal static partial void Release(nint obj);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    internal static partial nint Send(nint self, nint sel);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    internal static partial nint Send(nint self, nint sel, nint a);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    internal static partial nint Send(nint self, nint sel, nint a, nint b);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    internal static partial nint Send(nint self, nint sel, nint a, nint b, nint c);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    internal static partial nint Send(nint self, nint sel, nint a, nint b, nint c, nint d);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    internal static partial nint SendWithBool(nint self, nint sel, byte a);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    internal static partial nint SendWithBool(nint self, nint sel, nint a, byte b);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    internal static partial nint SendWithBool(nint self, nint sel, nint a, byte b, nint c);

    // BOOL は x64 では signed char、arm64 では bool。どちらも 1 バイトなので byte で受ける。
    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    private static partial byte SendByte(nint self, nint sel);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    private static partial byte SendByte(nint self, nint sel, nint a);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    private static partial byte SendByte(nint self, nint sel, nint a, nint b);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    private static partial byte SendByte(nint self, nint sel, nint a, nint b, nint c);

    internal static bool SendBool(nint self, nint sel) => SendByte(self, sel) != 0;
    internal static bool SendBool(nint self, nint sel, nint a) => SendByte(self, sel, a) != 0;
    internal static bool SendBool(nint self, nint sel, nint a, nint b) => SendByte(self, sel, a, b) != 0;
    internal static bool SendBool(nint self, nint sel, nint a, nint b, nint c) => SendByte(self, sel, a, b, c) != 0;

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    internal static partial long SendInt64(nint self, nint sel);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    internal static partial void SendRect(nint self, nint sel, CGRect rect);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    internal static partial void SendPoint(nint self, nint sel, CGPoint point);

    /// <summary>drawInRect:fromRect:operation:fraction:</summary>
    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    internal static partial void SendDraw(nint self, nint sel, CGRect rect, CGRect from, nuint operation, double fraction);

    /// <summary>initWithFileAtURL:size:scale:representationTypes:</summary>
    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    internal static partial nint SendThumbnailRequest(nint self, nint sel, nint url, CGSize size, double scale, nuint types);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    internal static partial void SendColorComponents(nint self, nint sel, double* r, double* g, double* b, double* a);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    private static partial CGRect SendRectArm64(nint self, nint sel);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend_stret")]
    private static partial void SendRectX64(CGRect* result, nint self, nint sel);

    // 16 バイトを超える構造体は、x64 では専用の入口が戻り値の格納先を第 1 引数で受け取る。arm64 にその入口はない。
    internal static CGRect GetRect(nint self, nint sel)
    {
        if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64) return SendRectArm64(self, sel);
        CGRect rect;
        SendRectX64(&rect, self, sel);
        return rect;
    }
}

/// <summary>同じスレッドで開いて閉じる autorelease pool。await をまたいではならない。</summary>
internal readonly ref struct AutoreleasePool
{
    private readonly nint _pool;

    private AutoreleasePool(nint pool) => _pool = pool;

    internal static AutoreleasePool Push() => new(ObjC.objc_autoreleasePoolPush());

    public void Dispose() => ObjC.objc_autoreleasePoolPop(_pool);
}
