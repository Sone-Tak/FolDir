using System.Text.Json;
using System.Text.Json.Serialization;
using FolDir.Mac.Core;

namespace FolDir.Mac.Services;

internal enum ViewMode { Details, Tiles }

internal enum ThemeChoice { System, Light, Dark }

internal sealed class SettingsData
{
    public double Width { get; set; } = 1180;
    public double Height { get; set; } = 760;
    public double SidebarWidth { get; set; } = 216;
    public double TileSize { get; set; } = 96;
    public ThemeChoice Theme { get; set; } = ThemeChoice.System;
    public ViewMode View { get; set; } = ViewMode.Details;
    public SortKey SortKey { get; set; } = SortKey.Name;
    public bool SortAscending { get; set; } = true;
    public bool ShowHidden { get; set; }
    public bool ShowDetails { get; set; } = true;
    public bool ShowExtensions { get; set; } = true;
    /// <summary>「デスクトップ」など、実際の名前と違う表示名。パスで引く。</summary>
    public Dictionary<string, string> Names { get; set; } = [];
    /// <summary>null は初回起動。既定のフォルダを並べる。</summary>
    public List<string>? Pins { get; set; }
}

[JsonSerializable(typeof(SettingsData))]
[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
internal sealed partial class SettingsJson : JsonSerializerContext;

internal static class Settings
{
    public static SettingsData Data { get; private set; } = new();
    public static event Action? PinsChanged;
    public static event Action? ThemeChanged;
    private static string? _file;

    private static string DefaultFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library/Application Support/FolDir/settings.json");
    /// <summary>ExploreMac という名前だったころの設定。まだ新しい設定がないときだけ読む。</summary>
    private static string OldFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library/Application Support/ExploreMac/settings.json");

    public static void Load(string? file = null)
    {
        _file = file ?? Environment.GetEnvironmentVariable("FOLDIR_SETTINGS") ?? DefaultFile;
        var source = _file == DefaultFile && !File.Exists(_file) && File.Exists(OldFile) ? OldFile : _file;
        try { Data = JsonSerializer.Deserialize(File.ReadAllText(source), SettingsJson.Default.SettingsData) ?? new(); Data.Names ??= []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { Data = new(); }
        if (Data.Pins is null)
        {
            var home = Places.Home;
            Data.Pins = new[] { "Desktop", "Documents", "Downloads", "Pictures", "Music", "Movies" }
                .Select(n => Path.Combine(home, n)).ToList();
        }
    }

    public static void Save()
    {
        if (_file is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var temp = _file + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(Data, SettingsJson.Default.SettingsData));
            File.Move(temp, _file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public static void SetTheme(ThemeChoice theme)
    {
        Data.Theme = theme;
        Save();
        ThemeChanged?.Invoke();
    }

    public static bool IsPinned(string path) => Data.Pins!.Contains(path);

    public static void TogglePin(string path)
    {
        if (!Data.Pins!.Remove(path)) Data.Pins.Add(path);
        Save();
        PinsChanged?.Invoke();
    }
}
