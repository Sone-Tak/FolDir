using System.Diagnostics;

namespace ExploreMac.Core;

/// <summary>zip の作成と展開。macOS に入っている ditto と zip を使う。</summary>
public static class Archives
{
    /// <summary>項目をまとめて zip にし、できたファイルのパスを返す。元の項目は同じフォルダにあること。</summary>
    public static string Compress(IReadOnlyList<string> sources, CancellationToken cancel = default)
    {
        var directory = PathUtil.Parent(sources[0]);
        var name = (sources.Count == 1 ? PathUtil.Name(sources[0]) : "アーカイブ") + ".zip";
        var staging = PathUtil.Join(directory, $".exploremac-{Guid.NewGuid():N}.zip");
        try
        {
            // ファイル 1 つに --keepParent を付けると、入っているフォルダの名前まで含まれてしまう。
            if (sources.Count == 1) Run("/usr/bin/ditto", ["-c", "-k", "--sequesterRsrc", .. Directory.Exists(sources[0]) ? new[] { "--keepParent" } : [], sources[0], staging], directory, name, cancel);
            // 「-」で始まる名前がオプションと取られないよう ./ を付ける。
            else Run("/usr/bin/zip", ["-r", "-q", "-y", staging, .. sources.Select(s => "./" + PathUtil.Name(s))], directory, name, cancel);
            var target = FileOps.UniqueName(name, directory);
            FileOps.RenameExclusive(staging, target, name);
            return target;
        }
        catch { FileOps.TryDelete(staging); throw; }
    }

    /// <summary>同じフォルダに展開し、できた項目のパスを返す。中身が 1 つだけならそのまま、複数ならフォルダにまとめる。</summary>
    public static string Expand(string archive, CancellationToken cancel = default)
    {
        var directory = PathUtil.Parent(archive);
        var name = PathUtil.Name(archive);
        var staging = PathUtil.Join(directory, $".exploremac-{Guid.NewGuid():N}");
        try
        {
            Run("/usr/bin/ditto", ["-x", "-k", archive, staging], directory, name, cancel);
            var items = Directory.GetFileSystemEntries(staging);
            var single = items.Length == 1;
            var wanted = single ? PathUtil.Name(items[0]) : Path.GetFileNameWithoutExtension(name);
            var target = FileOps.UniqueName(wanted, directory);
            FileOps.RenameExclusive(single ? items[0] : staging, target, wanted);
            if (single) FileOps.TryDelete(staging);
            return target;
        }
        catch { FileOps.TryDelete(staging); throw; }
    }

    private static void Run(string tool, string[] arguments, string directory, string name, CancellationToken cancel)
    {
        var info = new ProcessStartInfo(tool, arguments) { WorkingDirectory = directory, RedirectStandardError = true, RedirectStandardOutput = true };
        using var process = Process.Start(info)!;
        using var stop = cancel.Register(() => { try { process.Kill(); } catch (InvalidOperationException) { /* もう終わっている */ } });
        process.OutputDataReceived += (_, _) => { };
        process.BeginOutputReadLine();
        var error = process.StandardError.ReadToEnd().Trim();
        process.WaitForExit();
        cancel.ThrowIfCancellationRequested();
        if (process.ExitCode != 0) throw new OperationException(name, error.Length > 0 ? error.Split('\n')[^1] : "処理に失敗しました。");
    }
}
