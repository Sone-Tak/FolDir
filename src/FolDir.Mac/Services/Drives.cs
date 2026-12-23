using ExploreMac.Platform;

namespace ExploreMac.App.Services;

/// <summary>ドライブの一覧。応答しないネットワークドライブで画面が止まらないよう、裏で調べて覚えておく。</summary>
internal static class Drives
{
    private static bool _running, _again;
    public static IReadOnlyList<VolumeInfo> List { get; private set; } = [];
    public static event Action? Changed;

    public static async void Refresh()
    {
        if (_running) { _again = true; return; }
        _running = true;
        var found = await Task.Run(Volumes.List);
        _running = false;
        var same = found.SequenceEqual(List);
        List = found;
        if (!same) Changed?.Invoke();
        if (_again) { _again = false; Refresh(); }
    }
}
