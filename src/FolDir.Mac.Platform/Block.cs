using System.Runtime.InteropServices;

namespace FolDir.Mac.Platform;

/// <summary>
/// Objective-C のブロック。スタックに置いて渡し、受け取った側の Block_copy に複製させる。
/// 状態は GCHandle で持ち、1 度だけ呼ばれるコールバックの中で解放する。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct Block
{
    private const int HasSignature = 1 << 30;

    private nint _isa;
    private int _flags;
    private int _reserved;
    private nint _invoke;
    private Descriptor* _descriptor;
    private nint _handle;

    [StructLayout(LayoutKind.Sequential)]
    private struct Descriptor
    {
        public nuint Reserved;
        public nuint Size;
        public nint Signature;
    }

    private static readonly nint StackBlockClass =
        NativeLibrary.GetExport(NativeLibrary.Load("/usr/lib/libSystem.B.dylib"), "_NSConcreteStackBlock");

    internal Block(nint invoke, nint descriptor, GCHandle state)
    {
        _isa = StackBlockClass;
        _flags = HasSignature;
        _reserved = 0;
        _invoke = invoke;
        _descriptor = (Descriptor*)descriptor;
        _handle = GCHandle.ToIntPtr(state);
    }

    /// <summary>複製されたブロックからも参照されるので、解放しない。種類ごとに 1 つだけ作る。</summary>
    internal static nint CreateDescriptor(string signature)
    {
        var descriptor = (Descriptor*)NativeMemory.Alloc((nuint)sizeof(Descriptor));
        descriptor->Reserved = 0;
        descriptor->Size = (nuint)sizeof(Block);
        descriptor->Signature = Marshal.StringToCoTaskMemUTF8(signature);
        return (nint)descriptor;
    }

    internal static T TakeState<T>(Block* block) where T : class
    {
        var handle = GCHandle.FromIntPtr(block->_handle);
        var state = (T)handle.Target!;
        handle.Free();
        return state;
    }
}
