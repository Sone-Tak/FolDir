using System.Text.Json;
using System.Text.Json.Serialization;
using FolDir.Core;

namespace FolDir.Win.Services;

public enum AppTheme { System, Light, Dark }

public sealed class AppSettings
{
    public const double MinIconSize = 48, MediumIconSize = 64, LargeIconSize = 128, MaxIconSize = 224;

    /// <summary>詳細の一覧ではなく、アイコンを並べて表示する。</summary>
    public bool ShowIcons { get; set; }
    public double IconSize { get; set; } = MediumIconSize;
    public AppTheme Theme { get; set; }
    public bool ShowHidden { get; set; }
    public bool ShowExtensions { get; set; } = true;
    public bool ShowDetailsPane { get; set; }
    public SortColumn SortColumn { get; set; } = SortColumn.Name;
    public bool SortDescending { get; set; }
    public double SidebarWidth { get; set; } = 240;
    public double ModifiedWidth { get; set; } = 150;
    public double TypeWidth { get; set; } = 180;
    public double SizeWidth { get; set; } = 100;
    public int WindowWidth { get; set; }
    public int WindowHeight { get; set; }
    public List<string> Pinned { get; set; } = [];

    private static readonly string FilePath = Path.Join(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FolDir", "settings.json");

    public static AppSettings Current { get; } = Load();

    private static AppSettings Load()
    {
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllBytes(FilePath), SettingsJson.Default.AppSettings) ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    /// <summary>ピン留めを切り替えて保存する。ほかのウィンドウでの変更を消さないよう、先に読み直す。</summary>
    public void TogglePin(string path)
    {
        Pinned = Load().Pinned;
        if (!Pinned.Remove(path)) Pinned.Add(path);
        Save();
    }

    public void SaveOnClose()
    {
        Pinned = Load().Pinned;
        Save();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllBytes(FilePath, JsonSerializer.SerializeToUtf8Bytes(this, SettingsJson.Default.AppSettings));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 設定を保存できなくても、アプリの利用は続けられる。
        }
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJson : JsonSerializerContext;
