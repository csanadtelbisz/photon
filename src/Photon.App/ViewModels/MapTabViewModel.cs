using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;
using System.IO;
using Photon.App.Services;
using Photon.Core.IO;

namespace Photon.App.ViewModels;

public sealed partial class MapTabViewModel : TabItemViewModel
{
    private readonly AppServices _services;
    [ObservableProperty] private double? _latitude;
    [ObservableProperty] private double? _longitude;
    [ObservableProperty] private string _provider;
    [ObservableProperty] private string _apiKey;
    [ObservableProperty] private string _status = "Choose a photo with GPS coordinates to show its location.";
    [ObservableProperty] private ThumbnailItemViewModel? _currentItem;
    [ObservableProperty] private bool _includeSubdirectories;
    [ObservableProperty] private IReadOnlyList<MapPhoto> _photos = [];
    [ObservableProperty] private bool _isLoadingCoordinates;
    [ObservableProperty] private int _selectedFilesCount;
    [ObservableProperty] private int _coordinatesRenderedCount;
    private CancellationTokenSource? _gpsCts;
    private bool _hasCamera;
    private readonly Dictionary<string, List<FileEntry>> _recursiveFiles = new(PathKey.Comparer);
    private readonly Dictionary<string, (double Latitude, double Longitude)> _gps = new(PathKey.Comparer);
    private readonly HashSet<string> _gpsChecked = new(PathKey.Comparer);

    public MapTabViewModel(AppServices services)
    {
        _services = services;
        Title = "Map";
        Tooltip = "Map";
        CanClose = true;
        _provider = services.Settings.MapProvider;
        _apiKey = services.Settings.MapyApiKey;
        if (_provider == "Mapy.com" && string.IsNullOrWhiteSpace(_apiKey))
        {
            _provider = "OpenFreeMap";
            services.Settings.MapProvider = _provider;
            services.Store.Save();
            _ = RequestMapyKeyAsync();
        }
        services.SettingsChanged += key =>
        {
            if (key == nameof(Photon.Core.Settings.AppSettings.MapProvider)) Provider = services.Settings.MapProvider;
            if (key == nameof(Photon.Core.Settings.AppSettings.MapyApiKey)) ApiKey = services.Settings.MapyApiKey;
        };
    }

    public ObservableCollection<MapPanelOption> Panels { get; } = [];
    public AppServices Services => _services;
    public double CameraLongitude { get; private set; }
    public double CameraLatitude { get; private set; }
    public double CameraZoom { get; private set; } = 2;
    public double CameraBearing { get; private set; }
    public double CameraPitch { get; private set; }
    public string? CurrentPath => CurrentItem?.Entry.Path;
    public IReadOnlyList<string> VisiblePanelPaths => Panels.Where(p => p.IsChecked).Select(p => PathKey.Normalize(p.Tab.Path)).ToList();
    public string CoordinateStatus => IsLoadingCoordinates ? "Loading coordinates..." : $"{CoordinatesRenderedCount} files (of {SelectedFilesCount})";
    public string CoordinateTooltip => $"{SelectedFilesCount - CoordinatesRenderedCount} files have no GPS tag";

    public IReadOnlyList<string> Providers { get; } = ["OpenFreeMap", "OpenStreetMap", "OpenTopoMap", "Mapy.com"];

    partial void OnProviderChanged(string value)
    {
        if (value == "Mapy.com" && string.IsNullOrWhiteSpace(ApiKey))
        {
            Provider = "OpenFreeMap";
            _ = RequestMapyKeyAsync();
            return;
        }
        _services.Settings.MapProvider = value;
        _services.NotifyChanged(nameof(Photon.Core.Settings.AppSettings.MapProvider));
    }

    private async Task RequestMapyKeyAsync()
    {
        var key = await _services.Dialogs.PromptAsync("Mapy.com API key", "Enter an API key to use Mapy.com map tiles.", "");
        if (string.IsNullOrWhiteSpace(key))
        {
            Provider = "OpenFreeMap";
            _services.Settings.MapProvider = "OpenFreeMap";
            _services.NotifyChanged(nameof(Photon.Core.Settings.AppSettings.MapProvider));
            OnPropertyChanged(nameof(Provider));
            return;
        }
        ApiKey = key.Trim();
        _services.Settings.MapyApiKey = ApiKey;
        _services.NotifyChanged(nameof(Photon.Core.Settings.AppSettings.MapyApiKey));
        Provider = "Mapy.com";
    }

    partial void OnIncludeSubdirectoriesChanged(bool value)
    {
        OnPropertyChanged(nameof(VisiblePanelPaths));
        SchedulePhotoRefresh(rebuildPhotoData: true);
    }
    partial void OnIsLoadingCoordinatesChanged(bool value) => OnPropertyChanged(nameof(CoordinateStatus));
    partial void OnSelectedFilesCountChanged(int value)
    {
        OnPropertyChanged(nameof(CoordinateStatus));
        OnPropertyChanged(nameof(CoordinateTooltip));
    }
    partial void OnCoordinatesRenderedCountChanged(int value)
    {
        OnPropertyChanged(nameof(CoordinateStatus));
        OnPropertyChanged(nameof(CoordinateTooltip));
    }

    public void Show(double latitude, double longitude)
    {
        Latitude = latitude;
        Longitude = longitude;
        if (!_hasCamera)
        {
            CameraLongitude = longitude;
            CameraLatitude = latitude;
            CameraZoom = 11;
        }
        Status = CurrentItem?.Name ?? "";
    }

    public void Show(ThumbnailItemViewModel item, double latitude, double longitude)
    {
        if (!ReferenceEquals(CurrentItem, item))
        {
            if (CurrentItem is not null)
            {
                CurrentItem.PropertyChanged -= OnItemChanged;
                CurrentItem.DetachView();
            }
            CurrentItem = item;
            item.PropertyChanged += OnItemChanged;
            item.AttachView();
            if (!item.IsVideo) _ = _services.ViewImages.PreloadFullAsync(item.Entry);
        }
        Show(latitude, longitude);
        OnPropertyChanged(nameof(ThumbnailDataUrl));
        OnPropertyChanged(nameof(CurrentPath));
    }

    public void Deselect()
    {
        if (CurrentItem is not null)
        {
            CurrentItem.PropertyChanged -= OnItemChanged;
            CurrentItem.DetachView();
            CurrentItem = null;
        }
        Latitude = Longitude = null;
        Status = "";
        OnPropertyChanged(nameof(CurrentPath));
        OnPropertyChanged(nameof(ThumbnailDataUrl));
    }

    public void SetCamera(double longitude, double latitude, double zoom, double bearing, double pitch)
    {
        CameraLongitude = longitude;
        CameraLatitude = latitude;
        CameraZoom = zoom;
        CameraBearing = bearing;
        CameraPitch = pitch;
        _hasCamera = true;
    }

    public void UpdatePanels(IEnumerable<BrowserTabViewModel> tabs)
    {
        var open = tabs.ToList();
        foreach (var old in Panels.Where(p => !open.Contains(p.Tab)).ToList())
        {
            old.Dispose();
            Panels.Remove(old);
        }
        foreach (var tab in open.Where(t => Panels.All(p => !ReferenceEquals(p.Tab, t))))
            Panels.Add(new MapPanelOption(tab, () => SchedulePhotoRefresh()));
        SchedulePhotoRefresh(rebuildPhotoData: true);
    }

    public void InvalidatePanelFiles(BrowserTabViewModel tab)
    {
        _recursiveFiles.Remove(PathKey.Normalize(tab.Path));
        SchedulePhotoRefresh(rebuildPhotoData: true);
    }

    private void SchedulePhotoRefresh(bool rebuildPhotoData = false)
    {
        _gpsCts?.Cancel();
        OnPropertyChanged(nameof(VisiblePanelPaths));
        RefreshVisiblePhotosFromCache(rebuildPhotoData);
        var known = GetSelectedFiles(requireRecursiveCache: true, out var missingFolderScan);
        var missingGps = known.Select(f => PathKey.Normalize(f.Entry.Path)).Any(path => !_gpsChecked.Contains(path));
        if (!missingFolderScan && !missingGps)
        {
            IsLoadingCoordinates = false;
            return;
        }
        IsLoadingCoordinates = true;
        var cts = _gpsCts = new CancellationTokenSource();
        _ = RefreshPhotosAsync(cts.Token);
    }

    private async Task RefreshPhotosAsync(CancellationToken ct)
    {
        try
        {
            var files = await Task.Run(() => GetSelectedFiles(requireRecursiveCache: false, out _), ct);
            if (IncludeSubdirectories)
            {
                foreach (var option in Panels.Where(p => p.IsChecked && Directory.Exists(p.Tab.Path)))
                {
                    ct.ThrowIfCancellationRequested();
                    var root = PathKey.Normalize(option.Tab.Path);
                    if (!_recursiveFiles.ContainsKey(root))
                    {
                        var scanned = await Task.Run(() => CollectFiles([root], true, ct), ct);
                        _recursiveFiles[root] = scanned;
                    }
                }
                files = GetSelectedFiles(requireRecursiveCache: false, out _);
            }
            ct.ThrowIfCancellationRequested();
            SelectedFilesCount = files.Select(f => PathKey.Normalize(f.Entry.Path)).Distinct(PathKey.Comparer).Count();
            RefreshAllCachedPhotos();
            var missing = files.Select(f => f.Entry.Path).Distinct(PathKey.Comparer)
                .Where(path => !_gpsChecked.Contains(PathKey.Normalize(path))).ToList();
            if (missing.Count > 0 && _services.ExifTool.Service is { } exif)
            {
                var positions = await exif.ReadGpsPositionsAsync(missing, ct);
                foreach (var path in missing) _gpsChecked.Add(PathKey.Normalize(path));
                foreach (var (path, coordinates) in positions) _gps[PathKey.Normalize(path)] = coordinates;
            }
            ct.ThrowIfCancellationRequested();
            RefreshAllCachedPhotos();
            IsLoadingCoordinates = false;
        }
        catch (OperationCanceledException) { }
        catch { IsLoadingCoordinates = false; }
    }

    private void RefreshVisiblePhotosFromCache(bool rebuildPhotoData)
    {
        var files = GetSelectedFiles(requireRecursiveCache: true, out var missingFolderScan);
        SelectedFilesCount = files.Select(f => PathKey.Normalize(f.Entry.Path)).Distinct(PathKey.Comparer).Count();
        if (rebuildPhotoData) RefreshAllCachedPhotos();
        else RefreshRenderedCount();
        if (missingFolderScan) IsLoadingCoordinates = true;
    }

    private void RefreshAllCachedPhotos()
    {
        var photos = new List<MapPhoto>();
        foreach (var panel in Panels.Where(p => Directory.Exists(p.Tab.Path)))
        {
            var root = PathKey.Normalize(panel.Tab.Path);
            var files = IncludeSubdirectories && _recursiveFiles.TryGetValue(root, out var recursive)
                ? recursive : panel.Tab.List.Items.Where(i => !i.IsFolder).Select(i => i.Entry).ToList();
            foreach (var entry in files)
            {
                var path = PathKey.Normalize(entry.Path);
                if (!_gps.TryGetValue(path, out var position)) continue;
                photos.Add(new MapPhoto(entry.Path, position.Latitude, position.Longitude, root));
            }
        }
        Photos = photos;
        RefreshRenderedCount();
    }

    private void RefreshRenderedCount()
    {
        var visible = VisiblePanelPaths.ToHashSet(PathKey.Comparer);
        CoordinatesRenderedCount = Photos.Where(p => visible.Contains(p.PanelPath))
            .Select(p => PathKey.Normalize(p.Path)).Distinct(PathKey.Comparer).Count();
    }

    private List<PanelFile> GetSelectedFiles(bool requireRecursiveCache, out bool missingFolderScan)
    {
        var files = new List<PanelFile>();
        missingFolderScan = false;
        foreach (var panel in Panels.Where(p => p.IsChecked && Directory.Exists(p.Tab.Path)))
        {
            var root = PathKey.Normalize(panel.Tab.Path);
            if (IncludeSubdirectories)
            {
                if (_recursiveFiles.TryGetValue(root, out var recursive))
                    files.AddRange(recursive.Select(f => new PanelFile(root, f)));
                else
                {
                    missingFolderScan = true;
                    files.AddRange(panel.Tab.List.Items.Where(i => !i.IsFolder).Select(i => new PanelFile(root, i.Entry)));
                    if (requireRecursiveCache) continue;
                }
            }
            else files.AddRange(panel.Tab.List.Items.Where(i => !i.IsFolder).Select(i => new PanelFile(root, i.Entry)));
        }
        return files;
    }

    private static List<FileEntry> CollectFiles(IReadOnlyList<string> roots, bool recursive, CancellationToken ct)
    {
        var result = new List<FileEntry>();
        var pending = new Stack<string>(roots);
        var visited = new HashSet<string>(PathKey.Comparer);
        while (pending.TryPop(out var folder))
        {
            ct.ThrowIfCancellationRequested();
            if (!visited.Add(PathKey.Normalize(folder))) continue;
            try { result.AddRange(DirectoryScanner.ScanFiles(folder, ct)); } catch (IOException) { }
            if (recursive)
                foreach (var subdirectory in DirectoryScanner.GetSubdirectories(folder)) pending.Push(subdirectory);
        }
        return result;
    }

    public string? ThumbnailDataUrl
    {
        get
        {
            if (CurrentItem?.Thumbnail is not { } bitmap) return null;
            using var stream = new MemoryStream();
            bitmap.Save(stream, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            return "data:image/png;base64," + Convert.ToBase64String(stream.ToArray());
        }
    }

    private void OnItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ThumbnailItemViewModel.Thumbnail)) OnPropertyChanged(nameof(ThumbnailDataUrl));
    }

    public void Close()
    {
        _gpsCts?.Cancel();
        Deselect();
        foreach (var panel in Panels) panel.Dispose();
        Panels.Clear();
    }
}

public sealed record MapPhoto(string Path, double Latitude, double Longitude, string PanelPath);
internal sealed record PanelFile(string PanelPath, FileEntry Entry);

public sealed partial class MapPanelOption : ObservableObject
{
    private readonly Action _changed;
    private readonly System.ComponentModel.PropertyChangedEventHandler _tabChanged;
    [ObservableProperty] private bool _isChecked = true;

    public BrowserTabViewModel Tab { get; }
    public string Name => Tab.Title;
    public string Path => Tab.Path;
    partial void OnIsCheckedChanged(bool value) => _changed();

    public MapPanelOption(BrowserTabViewModel tab, Action changed)
    {
        Tab = tab;
        _changed = changed;
        _tabChanged = (_, e) =>
        {
            if (e.PropertyName == nameof(BrowserTabViewModel.Title)) OnPropertyChanged(nameof(Name));
            if (e.PropertyName == nameof(BrowserTabViewModel.Path))
            {
                OnPropertyChanged(nameof(Path));
                _changed();
            }
        };
        tab.PropertyChanged += _tabChanged;
    }

    public void Dispose() => Tab.PropertyChanged -= _tabChanged;
}
