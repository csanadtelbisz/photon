using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.Input;
using System.Collections.ObjectModel;
using Photon.Core.Settings;
using Photon.Core.Metadata;
using CommunityToolkit.Mvvm.ComponentModel;
using Photon.App.Services;

namespace Photon.App.ViewModels;

public sealed partial class FullScreenViewModel : ViewModelBase, IDisposable
{
    private readonly AppServices _services;
    private readonly ViewImageService _images;
    private readonly PanelViewModel _infoPanel;
    private readonly PanelViewModel _exifPanel;
    private readonly PanelViewModel _histogramPanel;
    private CancellationTokenSource? _cts;
    private ViewImage? _image;
    private bool _thumbnailPreloadStarted;
    private IReadOnlyDictionary<string, string> _bannerTags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public bool CurrentLoaded { get; private set; }

    [ObservableProperty] private VideoPlayerViewModel? _video;
    [ObservableProperty] private bool _isVideoBarVisible;
    [ObservableProperty] private bool _isPanelPinned;
    [ObservableProperty] private Bitmap? _bitmap;
    [ObservableProperty] private Size _sourceSize;
    [ObservableProperty] private string? _message;
    [ObservableProperty] private bool _isStripVisible;
    [ObservableProperty] private bool _isPanelVisible;
    [ObservableProperty] private double _zoomPercent;
    [ObservableProperty] private bool _isHudPinned;
    [ObservableProperty] private bool _isHudHover;

    public bool IsHudVisible => IsHudPinned || IsHudHover || VisibleBanners.Count > 0;
    public bool IsVideo => Video is not null;
    public Avalonia.Thickness VideoBarMargin => new(0, 0, 0, IsStripVisible ? 160 : 56);

    partial void OnVideoChanged(VideoPlayerViewModel? value) => OnPropertyChanged(nameof(IsVideo));

    partial void OnIsStripVisibleChanged(bool value) => OnPropertyChanged(nameof(VideoBarMargin));

    partial void OnIsHudPinnedChanged(bool value) => OnPropertyChanged(nameof(IsHudVisible));

    partial void OnIsHudHoverChanged(bool value) => OnPropertyChanged(nameof(IsHudVisible));

    public void ToggleHud() => IsHudPinned = !IsHudPinned;

    public FullScreenViewModel(AppServices services, ThumbnailListViewModel list)
    {
        List = list;
        _services = services;
        _images = services.ViewImages;
        var preview = new PreviewModel(services, list);
        _infoPanel = new InfoPanelViewModel(list);
        _exifPanel = new ExifPanelViewModel(list, services.ExifTool, () => services.Settings.ExifFavorites,
            () => services.Settings.MetadataTimestampFormat, () => services.Settings.MetadataGpsFormat, services.RequestMap);
        ((ExifPanelViewModel)_exifPanel).SetGpsFormatChanged(value => { services.Settings.MetadataGpsFormat = value; services.NotifyChanged(nameof(Photon.Core.Settings.AppSettings.MetadataGpsFormat)); });
        var histogram = new HistogramPanelViewModel(preview);
        _histogramPanel = histogram;
        preview.IsNeeded = () => histogram.IsActive;
        SidePanels = new PanelGroupViewModel([_infoPanel, _exifPanel, histogram]) { IsShown = false };
        SidePanels.Selected = _exifPanel;
        list.PropertyChanged += OnListChanged;
        services.SettingsChanged += OnSettingChanged;
    }

    public ThumbnailListViewModel List { get; }
    public AppServices Services => _services;
    public PanelGroupViewModel SidePanels { get; }
    public ObservableCollection<ViewerBannerDisplay> VisibleBanners { get; } = [];

    public string HudText
    {
        get
        {
            if (List.CurrentItem is not { } c) return "";
            var dims = c.Dimensions.Length > 0 ? $"  {c.Dimensions}" : "";
            var zoom = Bitmap is null ? "" : $"  {ZoomPercent:0}%";
            return $"{c.Name}  [{List.CurrentIndex + 1}/{List.TotalCount}]{dims}{zoom}";
        }
    }

    public bool TryToggleBanner(KeyEventArgs e)
    {
        foreach (var banner in _services.Settings.ViewerBanners)
        {
            if (string.IsNullOrWhiteSpace(banner.Shortcut)) continue;
            try
            {
                if (!KeyGesture.Parse(banner.Shortcut).Matches(e)) continue;
                banner.IsVisible = !banner.IsVisible;
                _services.NotifyChanged(nameof(AppSettings.ViewerBanners));
                return true;
            }
            catch (FormatException) { }
        }
        return false;
    }

    private void RefreshBanners()
    {
        VisibleBanners.Clear();
        var item = List.CurrentItem;
        if (item is null)
        {
            OnPropertyChanged(nameof(IsHudVisible));
            return;
        }
        var builtins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["FileName"] = item.Name,
            ["FilePath"] = Path.GetFullPath(item.Entry.Path),
            ["DirectoryPath"] = Path.GetDirectoryName(Path.GetFullPath(item.Entry.Path)) ?? "",
            ["PhotonOrderInCurrentSort"] = (List.CurrentIndex + 1).ToString(),
            ["PhotonNumberOfEntriesInCurrentScope"] = List.TotalCount.ToString(),
            ["PhotonScale"] = Bitmap is null ? "" : $"{ZoomPercent:0}%",
        };
        foreach (var tag in _bannerTags) builtins.TryAdd(tag.Key, tag.Value);
        foreach (var setting in _services.Settings.ViewerBanners.Where(b => b.IsVisible))
            VisibleBanners.Add(new ViewerBannerDisplay(setting.Name, setting.Shortcut,
                BannerTemplate.Expand(setting.Template, builtins)));
        OnPropertyChanged(nameof(IsHudVisible));
    }

    private async Task LoadBannerTagsAsync(ThumbnailItemViewModel item, CancellationToken ct)
    {
        _bannerTags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (_services.ExifTool.Service is { } exif)
        {
            try
            {
                var tags = await exif.ReadAllAsync(item.Entry.Path, ct);
                if (ct.IsCancellationRequested || !ReferenceEquals(List.CurrentItem, item)) return;
                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var tag in tags)
                {
                    values.TryAdd(tag.Name, tag.Value);
                    values.TryAdd($"{tag.Group}:{tag.Name}", tag.Value);
                }
                _bannerTags = values;
            }
            catch { }
        }
        RefreshBanners();
    }

    public event EventHandler? FileChanged;

    private void OnSettingChanged(string key)
    {
        if (key is nameof(Photon.Core.Settings.AppSettings.ExifFavorites)
            or nameof(Photon.Core.Settings.AppSettings.MetadataTimestampFormat)
            or nameof(Photon.Core.Settings.AppSettings.MetadataGpsFormat))
            ((ExifPanelViewModel)_exifPanel).RefreshFavorites();
        else if (key == nameof(AppSettings.ViewerBanners)) RefreshBanners();
    }

    public int MaxDimension
    {
        get => _images.MaxDimension;
        set => _images.MaxDimension = value;
    }

    partial void OnIsPanelVisibleChanged(bool value)
    {
        SidePanels.IsShown = value;
        if (!value) IsPanelPinned = false;
    }

    public void EnterDualMonitorMode()
    {
        IsPanelVisible = false;
        SidePanels.IsShown = false;
    }

    public void ShowInfoPanel()
    {
        if (_services.IsDualMonitorActive) _services.RequestMainPanel("info");
        else TogglePanel(_infoPanel);
    }

    public void ShowExifPanel()
    {
        if (_services.IsDualMonitorActive) _services.RequestMainPanel("exif");
        else TogglePanel(_exifPanel);
    }

    public void ShowHistogramPanel()
    {
        if (_services.IsDualMonitorActive) _services.RequestMainPanel("histogram");
        else TogglePanel(_histogramPanel);
    }

    public void MoveVertical(int direction) => List.MoveCurrent(direction * Math.Max(1, List.Columns), false);

    private void TogglePanel(PanelViewModel panel)
    {
        if (IsPanelVisible && IsPanelPinned && ReferenceEquals(SidePanels.Selected, panel))
        {
            IsPanelVisible = false;
            return;
        }

        SidePanels.Selected = panel;
        IsPanelVisible = true;
        IsPanelPinned = true;
    }

    partial void OnZoomPercentChanged(double value)
    {
        OnPropertyChanged(nameof(HudText));
        RefreshBanners();
    }

    public event EventHandler? Emptied;

    public bool IsFolderList => List.Path.Length > 0;

    public async Task DeleteCurrentAsync()
    {
        if (!IsFolderList || List.CurrentItem is not { IsFolder: false } item || _services.DeleteFiles is not { } delete) return;
        var path = item.Entry.Path;
        var index = List.CurrentIndex;
        if (item.IsVideo) SetVideo(null);
        if (!await delete([path]))
        {
            if (item.IsVideo) await LoadCurrentAsync();
            return;
        }

        if (List.Items.Any(i => Photon.Core.IO.PathKey.Equal(i.Entry.Path, path))) await List.RefreshAsync();
        if (List.Items.Count == 0)
        {
            Emptied?.Invoke(this, EventArgs.Empty);
            return;
        }

        List.MoveTo(Math.Clamp(index, 0, List.Items.Count - 1), false);
    }

    public async Task RenameCurrentAsync()
    {
        if (!IsFolderList || List.CurrentItem is not { IsFolder: false } item) return;
        if (item.IsVideo) SetVideo(null);
        await List.RenameCurrentAsync();
        if (item.IsVideo && ReferenceEquals(List.CurrentItem, item)) await LoadCurrentAsync();
    }

    public void CopyCurrent()
    {
        if (List.CurrentItem is { IsFolder: false } item) _services.CopyFiles?.Invoke([item.Entry.Path]);
    }

    public void Next() => List.MoveCurrent(1, false);

    public void Previous() => List.MoveCurrent(-1, false);

    public void First() => List.MoveTo(0, false);

    public void Last() => List.MoveTo(int.MaxValue, false);

    private void OnListChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ThumbnailListViewModel.CurrentItem)) _ = LoadCurrentAsync();
        else if (e.PropertyName == nameof(ThumbnailListViewModel.CurrentIndex))
        {
            OnPropertyChanged(nameof(HudText));
            RefreshBanners();
        }
    }

    public async Task LoadCurrentAsync()
    {
        _cts?.Cancel();
        CurrentLoaded = false;
        var cts = _cts = new CancellationTokenSource();
        var item = List.CurrentItem;
        OnPropertyChanged(nameof(HudText));
        FileChanged?.Invoke(this, EventArgs.Empty);
        _bannerTags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (item is not null) _ = LoadBannerTagsAsync(item, cts.Token);

        if (item is null)
        {
            SetVideo(null);
            SetImage(null);
            CurrentLoaded = true;
            return;
        }

        Message = null;
        SetVideo(null);
        if (item.IsVideo)
        {
            SetImage(null);
            SetVideo(new VideoPlayerViewModel(_services, item.Entry.Path));
            IsVideoBarVisible = true;
            CurrentLoaded = true;
            QueueNeighborAndThumbnailPreload();
            return;
        }

        if (item.Thumbnail is { } thumb && item.Width is { } w && item.Height is { } h)
            SetImage(new ViewImage(thumb, w, h, false, owned: false));

        var image = await _images.GetAsync(item.Entry);
        if (cts.IsCancellationRequested) return;

        if (image is null)
        {
            SetImage(null);
            Message = "This file cannot be displayed.";
        }
        else
        {
            SetImage(image);
        }

        CurrentLoaded = true;
        QueueNeighborAndThumbnailPreload();
    }

    public async Task LoadFullResolutionAsync()
    {
        var item = List.CurrentItem;
        if (item is null || _image is not { IsFull: false, Owned: true }) return;

        var full = await _images.LoadFullAsync(item.Entry);
        if (full is null) return;
        if (!ReferenceEquals(item, List.CurrentItem))
        {
            full.DisposeLater();
            return;
        }

        SetImage(full);
    }

    private void Prefetch()
    {
        var index = List.CurrentIndex;
        if (index < 0) return;
        var items = List.Items;
        var settings = _services.Settings;
        var ahead = Math.Clamp(settings.ViewerPreloadCount, 0, 20);
        var near = new List<Photon.Core.IO.FileEntry>();
        for (var d = 1; d <= ahead; d++)
        {
            if (index + d < items.Count) near.Add(items[index + d].Entry);
            if (index - d >= 0) near.Add(items[index - d].Entry);
        }

        _images.Prefetch(items[index].Entry, near, Math.Clamp(settings.ViewerKeepCount, 1, 100));
    }

    private void QueueNeighborAndThumbnailPreload()
    {
        Dispatcher.UIThread.Post(() =>
        {
            Prefetch();
            if (_thumbnailPreloadStarted) return;
            _thumbnailPreloadStarted = true;
            List.StartBackgroundPreload();
        }, DispatcherPriority.Background);
    }

    private void SetVideo(VideoPlayerViewModel? video)
    {
        var old = Video;
        Video = video;
        if (video is null) IsVideoBarVisible = false;
        else _services.ActiveVideo = video;
        old?.Dispose();
    }

    private void SetImage(ViewImage? image)
    {
        var old = _image;
        _image = image;
        SourceSize = image is null ? default : new Size(image.SourceWidth, image.SourceHeight);
        Bitmap = image?.Bitmap;
        if (old is { Cached: false }) old.DisposeLater();
        OnPropertyChanged(nameof(HudText));
        RefreshBanners();
    }

    public void Dispose()
    {
        _services.SettingsChanged -= OnSettingChanged;
        _cts?.Cancel();
        List.PropertyChanged -= OnListChanged;
        SetVideo(null);
        Bitmap = null;
        if (_image is { Cached: false }) _image.DisposeLater();
        _images.Trim(List.CurrentItem is { IsVideo: false } c ? [c.Entry.Path] : []);
    }
}
