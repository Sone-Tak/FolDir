using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ExploreMac.Platform;

/// <summary>Finder のサイドバーに出るドライブ。</summary>
public static unsafe class Volumes
{
    private const nint SkipHiddenVolumes = 1 << 1;
    private const nint EjectWholeDisk = 1 << 0;
    private const nint WithoutUI = 1 << 1;

    private static readonly nint MountedVolumes =
        ObjC.Sel("mountedVolumeURLsIncludingResourceValuesForKeys:options:");
    private static readonly nint Unmount = ObjC.Sel("unmountVolumeAtURL:options:completionHandler:");
    private static readonly nint GetResourceValue = ObjC.Sel("getResourceValue:forKey:error:");
    private static readonly nint BoolValue = ObjC.Sel("boolValue");
    private static readonly nint LongLongValue = ObjC.Sel("longLongValue");
    private static readonly nint BlockDescriptor = Block.CreateDescriptor("v16@?0@8");

    private static readonly nint IsVolumeKey = Key("NSURLIsVolumeKey");
    private static readonly nint NameKey = Key("NSURLVolumeLocalizedNameKey");
    private static readonly nint TotalKey = Key("NSURLVolumeTotalCapacityKey");
    private static readonly nint FreeKey = Key("NSURLVolumeAvailableCapacityKey");
    private static readonly nint ImportantFreeKey = Key("NSURLVolumeAvailableCapacityForImportantUsageKey");
    private static readonly nint BrowsableKey = Key("NSURLVolumeIsBrowsableKey");
    private static readonly nint InternalKey = Key("NSURLVolumeIsInternalKey");
    private static readonly nint EjectableKey = Key("NSURLVolumeIsEjectableKey");
    private static readonly nint RemovableKey = Key("NSURLVolumeIsRemovableKey");
    private static readonly nint LocalKey = Key("NSURLVolumeIsLocalKey");

    /// <summary>起動ディスクを先頭に、接続中のドライブを返す。応答しないネットワークドライブがあると時間がかかる。</summary>
    public static IReadOnlyList<VolumeInfo> List()
    {
        using var pool = AutoreleasePool.Push();
        return Foundation.Items(ObjC.Send(FileManager.Default, MountedVolumes, 0, SkipHiddenVolumes))
            .Where(url => Flag(url, BrowsableKey) ?? true)
            .Select(Describe)
            .OfType<VolumeInfo>()
            .OrderBy(volume => volume.Path != "/")
            .ToList();
    }

    /// <summary>ドライブを取り出す。成功なら null、失敗なら理由を返す。</summary>
    public static Task<string?> EjectAsync(string path) => Task.Run(() => Eject(path));

    private static VolumeInfo? Describe(nint url)
    {
        if (Foundation.PathOf(url) is not { } path) return null;

        var isStartup = path == "/";
        var isNetwork = !(Flag(url, LocalKey) ?? true);
        var isInternal = isStartup || (Flag(url, InternalKey) ?? false);
        // 外付けディスクは「取り出し可能」と報告されないことがあるが、Finder では取り出せる。
        var isEjectable = !isStartup
            && (!isInternal || isNetwork || Flag(url, EjectableKey) == true || Flag(url, RemovableKey) == true);
        // 空きを確保する機能のないドライブでは 0 になる。
        var free = Number(url, ImportantFreeKey) is > 0 and var important ? important : Number(url, FreeKey);

        return new VolumeInfo(
            Foundation.String(Value(url, NameKey)) ?? Path.GetFileName(path),
            path, Number(url, TotalKey) ?? 0, free ?? 0, isInternal, isEjectable, isNetwork);
    }

    private static Task<string?> Eject(string path)
    {
        using var pool = AutoreleasePool.Push();
        var url = Foundation.Url(path);
        if (Foundation.PathOf(url) == "/") return Task.FromResult<string?>("起動ディスクは取り出せません。");
        if (Flag(url, IsVolumeKey) != true) return Task.FromResult<string?>("ドライブが見つかりません。");

        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var options = Flag(url, LocalKey) == false ? WithoutUI : WithoutUI | EjectWholeDisk;
        var block = new Block(
            (nint)(delegate* unmanaged[Cdecl]<Block*, nint, void>)&OnUnmounted, BlockDescriptor, GCHandle.Alloc(completion));
        ObjC.Send(FileManager.Default, Unmount, url, options, (nint)(&block));
        return completion.Task;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnUnmounted(Block* block, nint error)
    {
        var completion = Block.TakeState<TaskCompletionSource<string?>>(block);
        using var pool = AutoreleasePool.Push();
        completion.TrySetResult(error == 0 ? null : Foundation.ErrorText(error));
    }

    private static nint Key(string name) => ObjC.Constant("Foundation", name);

    private static nint Value(nint url, nint key)
    {
        nint value = 0;
        return ObjC.SendBool(url, GetResourceValue, (nint)(&value), key, 0) ? value : 0;
    }

    private static bool? Flag(nint url, nint key) =>
        Value(url, key) is not 0 and var value ? ObjC.SendBool(value, BoolValue) : null;

    private static long? Number(nint url, nint key) =>
        Value(url, key) is not 0 and var value ? ObjC.SendInt64(value, LongLongValue) : null;
}
