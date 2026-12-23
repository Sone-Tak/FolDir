using System.Diagnostics;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using ExploreMac.App.Models;
using ExploreMac.App.Views;
using ExploreMac.Core;

namespace ExploreMac.App.Services;

/// <summary>
/// 実際のウィンドウで速さを測る。EXPLOREMAC_PROBE に保存先のフォルダを指定して起動したときだけ動き、
/// 結果とウィンドウの画像を書き出して終了する。ファイルには手を加えない。
/// EXPLOREMAC_PROBE_ONLY=launch なら起動だけ、EXPLOREMAC_PROBE_SEARCH に語を入れると検索も測る。
/// </summary>
internal static class Probe
{
    public static readonly string? Folder = Environment.GetEnvironmentVariable("EXPLOREMAC_PROBE");

    public static async void Run(MainWindow window)
    {
        var lines = new List<string>();
        var tab = window.ActiveTab;
        var opened = DateTime.UtcNow;
        while (tab.IsLoading) await Task.Delay(1);
        // 一覧を描いたコマが画面に出るまで待つ。
        for (var n = 0; n < 2; n++)
        {
            var drawn = new TaskCompletionSource();
            window.RequestAnimationFrame(_ => drawn.SetResult());
            await drawn.Task;
        }
        var shown = DateTime.UtcNow;
        // 開始時刻の取得は現地時間への変換を伴い、それ自体が遅いので最後に行う。
        var start = Process.GetCurrentProcess().StartTime.ToUniversalTime();
        lines.Add($"起動: ウィンドウ {(opened - start).TotalMilliseconds:F0} ms、一覧の描画 {(shown - start).TotalMilliseconds:F0} ms（{tab.Items.Count:N0} 項目）");
        if (Environment.GetEnvironmentVariable("EXPLOREMAC_PROBE_ONLY") != "launch")
        {
            // 前回の設定が残っていても、必ず詳細表示の名前順から測る。
            tab.SetView(ViewMode.Details);
            tab.SetOrder(new SortOrder(SortKey.Name, true));
            await Task.Delay(1200);
            Save(window, "details");
            lines.Add("詳細表示のスクロール: " + await Scroll(window, 23));
            lines.Add("詳細表示の高速スクロール: " + await Scroll(window, 700));
            window.Files.Canvas.Offset = 0;

            lines.Add("読み直し: " + await Measure(() => tab.Reload(), () => !tab.IsReloading));
            foreach (var key in new[] { SortKey.Modified, SortKey.Kind, SortKey.Size, SortKey.Name })
                lines.Add($"並べ替え {key}: " + await Measure(() => tab.SetOrder(new SortOrder(key, key == SortKey.Name)), () => !tab.IsArranging));
            lines.Add("すべて選択: " + await Measure(tab.Selection.All, () => true));
            lines.Add("全選択のまま読み直し: " + await Measure(() => tab.Reload(), () => !tab.IsReloading));
            lines.Add("選択を解除: " + await Measure(tab.Selection.Clear, () => true));

            tab.SetView(ViewMode.Tiles);
            await Task.Delay(1500);
            Save(window, "tiles");
            lines.Add("アイコン表示のスクロール: " + await Scroll(window, 23));
            tab.SetView(ViewMode.Details);
            if (Environment.GetEnvironmentVariable("EXPLOREMAC_PROBE_SEARCH") is { Length: > 0 } query)
            {
                lines.Add($"検索「{query}」: " + await Measure(() => { tab.Search(""); tab.Search(query); }, () => !tab.IsSearching) + $"、{tab.Items.Count:N0} 件");
                tab.Search("");
            }
            lines.Add($"メモリ {Process.GetCurrentProcess().WorkingSet64 / 1048576} MB、表示倍率 {window.RenderScaling}");
        }
        File.WriteAllLines(Path.Combine(Folder!, "probe.txt"), lines);
        window.Close();
    }

    /// <summary>5 回行い、終わるまでの時間と、その間に画面が止まった最長の時間の中央値を返す。</summary>
    private static async Task<string> Measure(Action run, Func<bool> done)
    {
        List<double> totals = [], stalls = [];
        for (var n = 0; n < 5; n++)
        {
            await Task.Delay(250);
            var clock = Stopwatch.StartNew();
            double last = 0, stall = 0, finished = 0;
            run();
            // 終わった後の描画も含めるため、少し余分に見張る。
            while (finished == 0 || clock.Elapsed.TotalMilliseconds - finished < 60)
            {
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
                var now = clock.Elapsed.TotalMilliseconds;
                stall = Math.Max(stall, now - last);
                if (finished == 0 && done()) finished = now;
                // 待っている間に画面が塞がれた分も数えられるよう、待つ前の時刻を起点にする。
                last = now;
                await Task.Delay(1);
            }
            totals.Add(finished);
            stalls.Add(stall);
        }
        totals.Sort();
        stalls.Sort();
        return $"完了 {totals[2]:F1} ms、画面の停止 {stalls[2]:F1} ms";
    }

    private static async Task<string> Scroll(MainWindow window, double step)
    {
        List<double> frames = [];
        var done = new TaskCompletionSource();
        TimeSpan last = default;
        var canvas = window.Files.Canvas;
        canvas.Offset = 0;
        var process = Process.GetCurrentProcess();
        var cpu = process.TotalProcessorTime;
        var allocated = GC.GetTotalAllocatedBytes();
        void Tick(TimeSpan now)
        {
            if (last != default) frames.Add((now - last).TotalMilliseconds);
            last = now;
            canvas.Offset += step;
            if (frames.Count < 300) window.RequestAnimationFrame(Tick); else done.SetResult();
        }
        window.RequestAnimationFrame(Tick);
        await done.Task;
        process.Refresh();
        cpu = process.TotalProcessorTime - cpu;
        allocated = GC.GetTotalAllocatedBytes() - allocated;
        frames.Sort();
        return $"中央値 {frames[150]:F1} ms、99% {frames[296]:F1} ms、20 ms 超え {frames.Count(f => f > 20)}/300 コマ、CPU {cpu.TotalMilliseconds / 300:F2} ms/コマ、割り当て {allocated / 300.0 / 1024:F0} KB/コマ";
    }

    private static void Save(MainWindow window, string name)
    {
        var scale = window.RenderScaling;
        using var image = new RenderTargetBitmap(new PixelSize((int)(window.Bounds.Width * scale), (int)(window.Bounds.Height * scale)), new Vector(96 * scale, 96 * scale));
        image.Render(window);
        image.Save(Path.Combine(Folder!, name + ".png"), PngBitmapEncoderOptions.Default);
    }
}
