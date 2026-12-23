using System.Text.Json;
using System.Text.Json.Serialization;
using FolDir.Core;

namespace FolDir.Win.Services;

public enum ViewMode { Details, MediumIcons, LargeIcons }

public sealed class AppSettings
{
    public ViewMode View { get; set; } = ViewMode.Details;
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
