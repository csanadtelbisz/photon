using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Photon.App.Services;
using Photon.Core.IO;
using Photon.Core.Metadata;
using Photon.Core.Settings;

namespace Photon.App.ViewModels;

public sealed partial class PreferencesTabViewModel : TabItemViewModel
{
    private readonly List<PreferenceItem> _all;

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string? _selectedCategory;

    public PreferencesTabViewModel(AppServices services)
    {
        Services = services;
        Title = "Preferences";
        Tooltip = "Preferences";
        CanClose = true;
        _all = Build(services);
        services.SettingsChanged += key =>
        {
            if (key is nameof(AppSettings.ViewerBanners) or nameof(AppSettings.ExternalApplications))
                _all.OfType<KeymapPreference>().FirstOrDefault()?.RefreshDynamic();
            if (_all.OfType<BoolPreference>().FirstOrDefault(p => p.SettingKey == key) is not { } pref) return;
            pref.Show(key switch
            {
                nameof(AppSettings.AutoStartVideos) => services.Settings.AutoStartVideos,
                nameof(AppSettings.DualMonitorMode) => services.Settings.DualMonitorMode,
                _ => services.Settings.LoopVideos,
            });
        };
        Recompute();
    }

    public AppServices Services { get; }

    public ObservableCollection<string> Categories { get; } = [];
    public ObservableCollection<PreferenceItem> VisibleItems { get; } = [];

    partial void OnSearchChanged(string value) => Recompute();

    partial void OnSelectedCategoryChanged(string? value) => FillItems();

    private static List<PreferenceItem> Build(AppServices services)
    {
        var s = services.Settings;
        void Changed(string key) => services.NotifyChanged(key);

        return
        [
            new ChoicePreference("Appearance", "Theme", "Color theme of the whole application.", ["Dark", "Light"], s.Theme,
                v => { s.Theme = v; Changed(nameof(s.Theme)); }),
            new BoolPreference("Appearance", "Dual monitor mode", "Keep the full screen viewer visible on another monitor. Toggle with Ctrl+Shift+D.", s.DualMonitorMode,
                v => { s.DualMonitorMode = v; Changed(nameof(s.DualMonitorMode)); }, settingKey: nameof(s.DualMonitorMode)),
            new ChoicePreference("Appearance", "Map provider", "Map tile provider used by the map tab.", ["OpenFreeMap", "OpenStreetMap", "OpenTopoMap", "Mapy.com"], s.MapProvider,
                v => { s.MapProvider = v; Changed(nameof(s.MapProvider)); }),
            new TextPreference("Appearance", "Mapy.com API key", "API key for Mapy.com map tiles.", s.MapyApiKey,
                v => { s.MapyApiKey = v.Trim(); Changed(nameof(s.MapyApiKey)); }, keywords: "map mapy tiles"),
            new NumberPreference("Appearance", "Interface font size", "Base font size of the user interface, in points.", s.UiFontSize, 8, 24, 0.5,
                v => { s.UiFontSize = v; Changed(nameof(s.UiFontSize)); }),

            new NumberPreference("Thumbnails", "Thumbnail width", "Width of the picture slot in a thumbnail tile, in display-independent points.", s.ThumbnailWidth, 64, 1024, 10,
                v => { s.ThumbnailWidth = (int)v; Changed(nameof(s.ThumbnailWidth)); }),
            new NumberPreference("Thumbnails", "Thumbnail height", "Height of the picture slot in a thumbnail tile, in display-independent points.", s.ThumbnailHeight, 48, 1024, 10,
                v => { s.ThumbnailHeight = (int)v; Changed(nameof(s.ThumbnailHeight)); }),
            new BoolPreference("Thumbnails", "Preload all thumbnails", "Load the thumbnails of the whole folder in the background, not only the visible ones.", s.PreloadThumbnails,
                v => { s.PreloadThumbnails = v; Changed(nameof(s.PreloadThumbnails)); }),
            new NumberPreference("Thumbnails", "Thumbnail cache size", "Memory used to keep decoded thumbnails, in megabytes.", s.ThumbnailCacheMb, 64, 8192, 64,
                v => { s.ThumbnailCacheMb = (int)v; Changed(nameof(s.ThumbnailCacheMb)); }),
            new NumberPreference("Thumbnails", "Tooltip delay", "Milliseconds the mouse must rest on a thumbnail before its tooltip shows. Use -1 to turn tooltips off.", s.TooltipDelayMs, -1, 5000, 50,
                v => { s.TooltipDelayMs = (int)v; Changed(nameof(s.TooltipDelayMs)); }),

            new NumberPreference("Full screen", "Photos to preload", "How many photos before and after the current one are loaded in full resolution ahead of time. 0 turns preloading off.", s.ViewerPreloadCount, 0, 20, 1,
                v => { s.ViewerPreloadCount = (int)v; Changed(nameof(s.ViewerPreloadCount)); }),
            new NumberPreference("Full screen", "Photos to keep in memory", "How many recently viewed photos stay decoded in memory. The current photo and all preloaded photos are always kept.", s.ViewerKeepCount, 1, 100, 1,
                v => { s.ViewerKeepCount = (int)v; Changed(nameof(s.ViewerKeepCount)); }),
            new ViewerBannerPreference(services),
            new ExternalAppsPreference(services),

            new ChoicePreference("Browsing", "Default sort order", "Sort field for thumbnail views.", Enum.GetNames<SortField>(), s.SortField.ToString(),
                v => { s.SortField = Enum.Parse<SortField>(v); Changed(nameof(s.SortField)); }),
            new BoolPreference("Browsing", "Sort ascending", "Ascending (A-Z, oldest first, smallest first) when on.", s.SortAscending,
                v => { s.SortAscending = v; Changed(nameof(s.SortAscending)); }),
            new TextPreference("Browsing", "Metadata file", "Filename used to store the custom thumbnail order and photo tags in each directory.", s.CustomSortFileName,
                v => { s.CustomSortFileName = Path.GetFileName(v.Trim()); Changed(nameof(s.CustomSortFileName)); }, keywords: "custom order sort tag ini"),

            new BoolPreference("Video", "Auto-start videos", "Start playing a video as soon as it is shown in the preview or in full screen.", s.AutoStartVideos,
                v => { s.AutoStartVideos = v; Changed(nameof(s.AutoStartVideos)); }, settingKey: nameof(s.AutoStartVideos)),
            new BoolPreference("Video", "Loop playback", "Play a video again from the start when it ends.", s.LoopVideos,
                v => { s.LoopVideos = v; Changed(nameof(s.LoopVideos)); }, settingKey: nameof(s.LoopVideos)),
            new TextPreference("Video", "FFmpeg path", "Full path of ffmpeg.exe. Leave empty to find ffmpeg on PATH.", s.FfmpegPath ?? "",
                v => { s.FfmpegPath = string.IsNullOrWhiteSpace(v) ? null : v.Trim(); Changed(nameof(s.FfmpegPath)); }, keywords: "compress ffmpeg video"),
            new NumberPreference("Video", "Video compression CRF", "Lower values produce higher quality and larger files.", s.VideoCompressionCrf, 0, 51, 1,
                v => { s.VideoCompressionCrf = (int)v; Changed(nameof(s.VideoCompressionCrf)); }),
            new ChoicePreference("Video", "Video compression preset", "FFmpeg encoding speed and compression tradeoff.",
                ["ultrafast", "superfast", "veryfast", "faster", "fast", "medium", "slow", "slower", "veryslow"], s.VideoCompressionPreset,
                v => { s.VideoCompressionPreset = v; Changed(nameof(s.VideoCompressionPreset)); }),
            new NumberPreference("Video", "Concurrent compression jobs", "Number of FFmpeg jobs to run in parallel.", s.CompressionConcurrentJobs, 1, 16, 1,
                v => { s.CompressionConcurrentJobs = (int)v; Changed(nameof(s.CompressionConcurrentJobs)); }),
            new NumberPreference("Compression", "Photo maximum edge (pixels)", "Photos are scaled down so their longer edge is at most this many pixels, preserving aspect ratio. JPEG output uses high quality encoding.", s.PhotoMaxEdgePixels, 500, 20000, 100,
                v => { s.PhotoMaxEdgePixels = (int)v; Changed(nameof(s.PhotoMaxEdgePixels)); }),

            new TextPreference("Metadata", "ExifTool path", "Full path of the exiftool executable. Leave empty to find it on PATH.", s.ExifToolPath ?? "",
                v =>
                {
                    s.ExifToolPath = string.IsNullOrWhiteSpace(v) ? null : v.Trim();
                    services.ExifTool.Configure(s.ExifToolPath);
                    Changed(nameof(s.ExifToolPath));
                }, keywords: "exif metadata"),
            new TextPreference("Metadata", "Timestamp format", "C# date and time template used to display metadata timestamps.", s.MetadataTimestampFormat,
                v => { s.MetadataTimestampFormat = v; Changed(nameof(s.MetadataTimestampFormat)); },
                defaultValue: () => "yyyy-MM-dd HH:mm:ss zzz", keywords: "date time timestamp", helpUrl: "https://learn.microsoft.com/dotnet/standard/base-types/custom-date-and-time-format-strings"),
            new ChoicePreference("Metadata", "GPS format", "Display format for GPS coordinates in metadata.", MetadataValueFormatter.GpsFormats, s.MetadataGpsFormat,
                v => { s.MetadataGpsFormat = v; Changed(nameof(s.MetadataGpsFormat)); }),
            new TextPreference("Metadata", "Favorite EXIF tags",
                "Shown first in the EXIF panel. One per line: Label=Tag1|Tag2 where the first existing tag wins, and Tag1+Tag2 joins values. Example: Date taken=DateTimeOriginal+OffsetTimeOriginal|CreateDate",
                string.Join('\n', s.ExifFavorites),
                v =>
                {
                    s.ExifFavorites = v.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
                    Changed(nameof(s.ExifFavorites));
                }, multiline: true, defaultValue: () => string.Join('\n', ExifFavorites.Defaults), keywords: "exif tags favorites"),

            new KeymapPreference(services),
        ];
    }

    private void Recompute()
    {
        var query = Search.Trim();
        var matching = _all.Where(i => i.Matches(query)).ToList();
        var categories = matching.Select(i => i.Category).Distinct().ToList();
        var previous = SelectedCategory;

        Categories.Clear();
        foreach (var c in categories) Categories.Add(c);

        var selected = previous is not null && categories.Contains(previous) ? previous : categories.FirstOrDefault();
        SelectedCategory = selected;
        FillItems();
    }

    private void FillItems()
    {
        var query = Search.Trim();
        VisibleItems.Clear();
        foreach (var i in _all.Where(i => i.Category == SelectedCategory && i.Matches(query)))
        {
            (i as KeymapPreference)?.ApplyFilter(query);
            VisibleItems.Add(i);
        }
    }
}
