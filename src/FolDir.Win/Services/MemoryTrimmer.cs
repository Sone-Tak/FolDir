using Microsoft.UI.Dispatching;

namespace FolDir.Win.Services;

/// <summary>
/// 一覧の読み込みや並べ替えで一時的に使ったメモリを、操作が落ち着いてから OS に返す。
/// .NET は次に使うときのために空きを抱え続けるので、大きなフォルダーを開くと増えたままになる。
/// </summary>
internal static class MemoryTrimmer
{
    // これより増えていなければ、返しても差が出ない。
    private const long Worthwhile = 6 * 1024 * 1024;

    private static DispatcherQueueTimer? _timer;
    private static long _kept;

    /// <summary>UI スレッドから呼ぶ。続けて呼ばれている間は先に延ばす。</summary>
    public static void Request()
    {
        if (_timer is null)
        {
            _timer = App.DispatcherQueue.CreateTimer();
            _timer.Interval = TimeSpan.FromSeconds(1.5);
            _timer.IsRepeating = false;
            _timer.Tick += (_, _) => _ = Task.Run(Trim);
        }
        _timer.Stop();
        _timer.Start();
    }

    private static void Trim()
    {
        if (GC.GetTotalMemory(false) - _kept < Worthwhile) return;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        _kept = GC.GetTotalMemory(false);
    }
}
