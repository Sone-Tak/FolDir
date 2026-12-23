using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ExploreMac.Core;

/// <summary>
/// 1 つのフォルダ直下の変化を FSEvents で知らせる。<paramref name="onChange"/> は専用のキュー上で呼ばれる。
/// 使い終わったら必ず Dispose すること。
/// </summary>
public sealed unsafe class FolderWatcher : IDisposable
{
    private readonly State _state;
    private readonly GCHandle _handle;
    private nint _stream;
    private nint _queue;

    public FolderWatcher(string path, Action onChange)
    {
        // イベントは解決済みのパスで届く（/tmp ではなく /private/tmp）。
        var resolved = LibSystem.RealPath(path) ?? path;
        _state = new State(path, resolved, onChange);
        var handle = GCHandle.Alloc(_state);
        var text = CoreFoundation.StringCreate(0, resolved, CoreFoundation.EncodingUtf8);
        var array = CoreFoundation.ArrayCreate(0, &text, 1, CoreFoundation.ArrayTypeCallbacks);
        var context = new CoreServices.StreamContext { Info = GCHandle.ToIntPtr(handle) };
        _stream = CoreServices.FSEventStreamCreate(0, &Callback, &context, array, CoreServices.SinceNow, 0.25,
            CoreServices.NoDefer | CoreServices.WatchRoot);
        CoreFoundation.Release(array);
        CoreFoundation.Release(text);
        if (_stream == 0)
        {
            handle.Free();
            return;
        }
        _queue = Dispatch.QueueCreate("exploremac.watcher", 0);
        _handle = handle;
        CoreServices.FSEventStreamSetDispatchQueue(_stream, _queue);
        CoreServices.FSEventStreamStart(_stream);
    }

    public void Dispose()
    {
        var stream = Interlocked.Exchange(ref _stream, 0);
        if (stream == 0) return;
        _state.Disposed = true;
        CoreServices.FSEventStreamStop(stream);
        CoreServices.FSEventStreamInvalidate(stream);
        CoreServices.FSEventStreamRelease(stream);
        // キューは直列なので、ここで積んだ解放は実行中のコールバックの後になる。
        Dispatch.Async(_queue, GCHandle.ToIntPtr(_handle), &Free);
        Dispatch.Release(_queue);
        if (Monitor.TryEnter(_state, TimeSpan.FromSeconds(1))) Monitor.Exit(_state);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Free(nint handle) => GCHandle.FromIntPtr(handle).Free();

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Callback(nint stream, nint info, nuint count, byte** paths, uint* flags, ulong* ids)
    {
        try
        {
            var state = (State)GCHandle.FromIntPtr(info).Target!;
            for (nuint i = 0; i < count; i++)
            {
                if ((flags[i] & (CoreServices.MustScanSubDirs | CoreServices.RootChanged)) == 0
                    && !state.IsWatched(Marshal.PtrToStringUTF8((nint)paths[i]) ?? ""))
                    continue;
                lock (state)
                    if (!state.Disposed) state.OnChange();
                return;
            }
        }
        catch (Exception e)
        {
            // ネイティブ側へ例外を抜けさせるとプロセスが落ちる。
            System.Diagnostics.Trace.TraceError(e.ToString());
        }
    }

    private sealed class State(string path, string resolved, Action onChange)
    {
        private readonly Stat? _identity = LibSystem.TryStat(resolved, out var st) ? st : null;
        public readonly Action OnChange = onChange;
        public volatile bool Disposed;

        public bool IsWatched(string changed)
        {
            if (changed.Length > 1 && changed.EndsWith('/')) changed = changed[..^1];
            if (changed == resolved || changed == path) return true;
            // 大文字小文字や正規化の違うパスで監視した場合に備える。
            return _identity is { } mine && LibSystem.TryStat(changed, out var other)
                && other.Device == mine.Device && other.Inode == mine.Inode;
        }
    }
}
