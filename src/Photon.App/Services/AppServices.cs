using Avalonia;
using Avalonia.Styling;
using Photon.Core.Settings;

namespace Photon.App.Services;

public sealed class AppServices
{
    public AppServices()
    {
        Store = new SettingsStore();
        Favorites = new FavoritesService(Store);
        Thumbnails = new ThumbnailService();
        Dialogs = new DialogService();
        Hotkeys = new HotkeyService(Store.Settings.KeyBindings);
        ExifTool = new ExifToolHolder();
        ExifTool.Configure(Store.Settings.ExifToolPath);
        TimeInfos = new TimeInfoService(ExifTool);
    }

    public SettingsStore Store { get; }
    public AppSettings Settings => Store.Settings;
    public FavoritesService Favorites { get; }
    public ThumbnailService Thumbnails { get; }
    public DialogService Dialogs { get; }
    public HotkeyService Hotkeys { get; }
    public ExifToolHolder ExifTool { get; }
    public double DisplayScaling { get; set; } = 1;
    public ViewImageService ViewImages { get; } = new();
    public TimeInfoService TimeInfos { get; }
    public ViewModels.VideoPlayerViewModel? ActiveVideo { get; set; }

    public event Action<string>? SettingsChanged;

    public void NotifyChanged(string key)
    {
        Store.Save();
        ApplySettings();
        SettingsChanged?.Invoke(key);
    }

    public void ApplySettings()
    {
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = Settings.Theme == "Light" ? ThemeVariant.Light : ThemeVariant.Dark;
            app.Resources["ControlContentThemeFontSize"] = Math.Clamp(Settings.UiFontSize, 8, 32);
        }

        ThumbnailMetrics.Update(Settings.ThumbnailWidth, Settings.ThumbnailHeight, DisplayScaling);
        Thumbnails.DecodeSize = ThumbnailMetrics.DecodeSize;
        Thumbnails.CapacityBytes = Math.Max(64, Settings.ThumbnailCacheMb) * 1024L * 1024;
    }
}
