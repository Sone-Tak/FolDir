using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using FolDir.Core;
using FolDir.Win.Services;
using FolDir.Win.Shell;
using Microsoft.UI.Xaml.Media;

namespace FolDir.Win.ViewModels;

/// <summary>左側のツリーとホーム画面に並ぶ場所。</summary>
public partial class Place : ObservableObject
{
    public required string Name { get; init; }
    public required string Path { get; init; }
    public bool IsPinned { get; init; }
    [ObservableProperty] public partial ImageSource? Icon { get; set; }

    public void LoadIcon(int pixels) =>
        IconService.Instance.LoadPath(Path == TabViewModel.Home ? ShellHome : Path, pixels, image => Icon = image);

    // エクスプローラーの「ホーム」。絵柄を借りるためだけに使う。
    private const string ShellHome = "shell:::{f874310e-b6b7-47dc-bc84-b9e6b38f5903}";
}

public sealed partial class NavNode : Place
{
    private bool _loaded;

    public ObservableCollection<NavNode> Children { get; } = [];
    [ObservableProperty] public partial bool HasUnrealizedChildren { get; set; }
    [ObservableProperty] public partial bool IsExpanded { get; set; }

    public async Task LoadChildrenAsync()
    {
        if (_loaded || !HasUnrealizedChildren) return;
        _loaded = true;
        var names = await Task.Run(() => DirectoryReader.ReadFolderNames(Path, AppSettings.Current.ShowHidden));
        foreach (var name in names)
        {
            var child = new NavNode { Name = name, Path = System.IO.Path.Join(Path, name), HasUnrealizedChildren = true };
            child.LoadIcon(IconPixels);
            Children.Add(child);
        }
        HasUnrealizedChildren = false;
    }

    /// <summary>次に開いたとき、読み直すようにする。</summary>
    public void Collapse()
    {
        if (!_loaded) return;
        Children.Clear();
        _loaded = false;
        HasUnrealizedChildren = true;
    }

    public static int IconPixels { get; set; } = 32;
}

public sealed partial class DrivePlace : Place
{
    public double UsedPercent { get; init; }
    public string FreeText { get; init; } = "";
    public bool IsNearlyFull => UsedPercent >= 90;
}

internal static class Places
{
    private static readonly (string Id, string Name)[] Known =
    [
        ("B4BFCC3A-DB2C-424C-B029-7FE99A87C641", "デスクトップ"),
        ("374DE290-123F-4565-9164-39C4925E467B", "ダウンロード"),
        ("FDD39AD0-238F-46AF-ADB4-6C85480369C7", "ドキュメント"),
        ("33E28130-4E1E-4676-835A-98395C3BC3BB", "ピクチャ"),
        ("4BD8D571-6D19-48D3-BE97-422220080E43", "ミュージック"),
        ("18989B1D-99B5-455B-841C-AB7C74E4DDFC", "ビデオ"),
    ];

    public static List<(string Name, string Path, bool Pinned)> QuickAccess()
    {
        var result = new List<(string, string, bool)>();
        foreach (var (id, name) in Known)
        {
            if (ShellInfo.KnownFolder(id) is { } path) result.Add((name, path, false));
        }
        foreach (var path in AppSettings.Current.Pinned) result.Add((PathText.DisplayName(path), path, true));
        return result;
    }

    /// <summary>応答しないネットワークドライブがあり得るので、UI スレッドの外で呼ぶ。</summary>
    public static List<DrivePlace> Drives()
    {
        var result = new List<DrivePlace>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            string letter = drive.Name.TrimEnd('\\');
            try
            {
                if (!drive.IsReady) continue;
                string label = drive.VolumeLabel.Length > 0 ? drive.VolumeLabel : drive.DriveType switch
                {
                    DriveType.Removable => "リムーバブル ディスク",
                    DriveType.Network => "ネットワーク ドライブ",
                    DriveType.CDRom => "光学ドライブ",
                    _ => "ローカル ディスク",
                };
                long total = drive.TotalSize, free = drive.AvailableFreeSpace;
                result.Add(new DrivePlace
                {
                    Name = $"{label} ({letter})",
                    Path = drive.Name,
                    UsedPercent = total == 0 ? 0 : 100.0 * (total - free) / total,
                    FreeText = $"空き {PathText.Size(free)} / {PathText.Size(total)}",
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                result.Add(new DrivePlace { Name = letter, Path = drive.Name });
            }
        }
        return result;
    }
}
