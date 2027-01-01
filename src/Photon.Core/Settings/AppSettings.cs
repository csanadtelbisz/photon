using System.Text.Json;
using System.Text.Json.Serialization;
using Photon.Core.IO;

namespace Photon.Core.Settings;

public sealed class KeyBindingSetting
{
    public string Command { get; set; } = "";
    public string Gesture { get; set; } = "";
    public string Context { get; set; } = "global";
}

public sealed class AppSettings
{
    public string? ExifToolPath { get; set; }
    public string? FfmpegPath { get; set; }
    public int PhotoMaxEdgePixels { get; set; } = 4000;
    public int CompressionDiscardGainLimitPercent { get; set; } = 20;
    public int VideoCompressionCrf { get; set; } = 23;
    public string VideoCompressionPreset { get; set; } = "medium";
    public int CompressionConcurrentJobs { get; set; } = 4;
    public List<string> Favorites { get; set; } = [];
    public List<string> Recent { get; set; } = [];
    public List<string> OpenTabs { get; set; } = [];
    public int ActiveTab { get; set; }
    public SortField SortField { get; set; } = SortField.Name;
    public bool SortAscending { get; set; } = true;
    public string CustomSortFileName { get; set; } = ".photon.ini";
    public double LeftPanelWidth { get; set; } = 340;
    public double LeftTopHeight { get; set; } = 340;
    public double WindowWidth { get; set; } = 1400;
    public double WindowHeight { get; set; } = 850;
    public bool WindowMaximized { get; set; }
    public List<string> ClosedPanels { get; set; } = [];
    public Dictionary<string, string> SelectedPanels { get; set; } = [];
    public List<KeyBindingSetting> KeyBindings { get; set; } = [];
    public List<string> ExifFavorites { get; set; } = [.. Metadata.ExifFavorites.Defaults];
    public string BatchRenameTemplate { get; set; } = "[N]";
    public string Theme { get; set; } = "Dark";
    public bool DualMonitorMode { get; set; }
    public string MetadataTimestampFormat { get; set; } = "yyyy-MM-dd HH:mm:ss zzz";
    public string MetadataGpsFormat { get; set; } = "48.858370, -2.294481";
    public string MapProvider { get; set; } = "OpenFreeMap";
    public string MapyApiKey { get; set; } = "";
    public double UiFontSize { get; set; } = 13;
    public int ThumbnailWidth { get; set; } = 240;
    public int ThumbnailHeight { get; set; } = 180;
    public int ThumbnailCacheMb { get; set; } = 512;
    public bool PreloadThumbnails { get; set; } = true;
    public int ViewerPreloadCount { get; set; } = 2;
    public int ViewerKeepCount { get; set; } = 5;
    public List<ViewerBannerSetting> ViewerBanners { get; set; } =
    [
        new ViewerBannerSetting
        {
            Name = "File name, order, size, zoom scale",
            Template = "$FileName [$PhotonOrderInCurrentSort/$PhotonNumberOfEntriesInCurrentScope] $ExifImageWidth×$ExifImageHeight $PhotonScale",
            Shortcut = "N",
            IsVisible = true,
        },
    ];
    public List<ExternalApplicationSetting> ExternalApplications { get; set; } = [];
    public int TooltipDelayMs { get; set; } = 300;
    public bool AutoStartVideos { get; set; }
    public bool LoopVideos { get; set; }
}

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _file;

    public SettingsStore(string? file = null)
    {
        _file = file ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Photon", "settings.json");
        Settings = Load();
    }

    public AppSettings Settings { get; }

    private AppSettings Load()
    {
        try
        {
            if (File.Exists(_file))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_file), Json) ?? new AppSettings();
        }
        catch
        {
        }

        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var tmp = _file + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Settings, Json));
            File.Move(tmp, _file, true);
        }
        catch
        {
        }
    }
}
