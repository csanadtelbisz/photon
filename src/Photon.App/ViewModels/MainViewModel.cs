using CommunityToolkit.Mvvm.ComponentModel;
using Photon.App.Services;
using Photon.Core.Imaging;
using Photon.Core.IO;
using Microsoft.VisualBasic.FileIO;
using Photon.Core.Metadata;
using Avalonia.Threading;

namespace Photon.App.ViewModels;

public sealed partial class MainViewModel : ViewModelBase, ICurrentFileSource
{
    private readonly ExifPanelViewModel _exifPanel;
    private readonly InfoPanelViewModel _infoPanel;
    private readonly HistogramPanelViewModel _histogramPanel;
    private CancellationTokenSource? _prefetchCts;
    private bool _isFullScreenOpen;
    private BrowserTabViewModel? _watchedTab;
    private MapTabViewModel? _watchedMapTab;
    private BrowserTabViewModel? _lastBrowserTab;
    private readonly string? _launchFilePath;
    private string[] _copiedFilePaths = [];
    private readonly List<NavigationState> _navigationHistory = [];
    private int _navigationIndex = -1;
    private bool _navigationHistoryReady;
    private bool _restoringNavigation;
    private bool _historyCaptureQueued;

    private sealed record NavigationState(TabItemViewModel? Tab, string? FolderPath, string? PhotoPath,
        string? TopPanel, string? BottomPanel, string[] OpenPanels);

    public MainViewModel(AppServices services, string? launchFilePath = null)
    {
        Services = services;
        _launchFilePath = launchFilePath is not null && File.Exists(launchFilePath)
            && ImageFormats.IsSupported(Path.GetExtension(launchFilePath)) ? PathKey.Normalize(launchFilePath) : null;
        Actions = new FolderActions(services);

        Folders = new FoldersPanelViewModel();
        Favorites = new FavoritesPanelViewModel(services.Favorites);
        TopGroup = new PanelGroupViewModel([Folders, Favorites]);

        Preview = new PreviewModel(services, this);
        var previewPanel = new PreviewPanelViewModel(Preview);
        _histogramPanel = new HistogramPanelViewModel(Preview);
        Preview.IsNeeded = () => previewPanel.IsActive || _histogramPanel.IsActive;
        Preview.VideoAllowed = () => previewPanel.IsActive && !IsFullScreenOpen;
        _infoPanel = new InfoPanelViewModel(this);
        _exifPanel = new ExifPanelViewModel(this, services.ExifTool, () => services.Settings.ExifFavorites,
            () => services.Settings.MetadataTimestampFormat, () => services.Settings.MetadataGpsFormat, services.RequestMap);
        _exifPanel.SetGpsFormatChanged(value => { services.Settings.MetadataGpsFormat = value; services.NotifyChanged(nameof(Photon.Core.Settings.AppSettings.MetadataGpsFormat)); });
        BottomGroup = new PanelGroupViewModel([previewPanel, _infoPanel, _exifPanel, _histogramPanel]);
        services.SettingsChanged += OnSettingChanged;
        services.MapRequested += path => _ = OpenMapAsync(path);
        services.MapPhotoSelected += path => SelectMapPhoto(path, false);
        services.MapPhotoOpened += path => SelectMapPhoto(path, true);
        services.MapPhotoDeselected += DeselectMapPhoto;
        Tabs.Items.CollectionChanged += (_, _) => RefreshMapPanels();

        RestorePanels();
        Tabs.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TabSet.Selected)) OnActiveTabChanged();
        };
        TopGroup.PropertyChanged += OnPanelHistoryChanged;
        BottomGroup.PropertyChanged += OnPanelHistoryChanged;
        TopGroup.Items.CollectionChanged += (_, _) => RecordNavigationState();
        BottomGroup.Items.CollectionChanged += (_, _) => RecordNavigationState();

        services.DeleteFiles = DeleteFilesAsync;
        services.CopyFiles = paths => _copiedFilePaths = paths.ToArray();
        Actions.FolderRenamed += async (_, e) => await OnFolderRenamedAsync(e.Old, e.New);
        Actions.FolderCreated += async (_, e) => await OnFolderCreatedAsync(e.Parent, e.Created);
        RegisterCommands();
    }

    public AppServices Services { get; }
    public FolderActions Actions { get; }
    public TabSet Tabs { get; } = new();
    public PanelGroupViewModel TopGroup { get; }
    public PanelGroupViewModel BottomGroup { get; }
    public FoldersPanelViewModel Folders { get; }
    public FavoritesPanelViewModel Favorites { get; }
    public PreviewModel Preview { get; }
    public bool IsFullScreenOpen
    {
        get => _isFullScreenOpen;
        set
        {
            _isFullScreenOpen = value;
            if (value)
            {
                _prefetchCts?.Cancel();
                Preview.StopVideo();
                return;
            }

            Preview.Invalidate();
            PrefetchCurrent();
        }
    }

    public BrowserTabViewModel? ActiveTab => Tabs.Selected as BrowserTabViewModel;
    public string? LaunchFilePath => _launchFilePath;
    public ThumbnailItemViewModel? CurrentItem => Tabs.Selected is MapTabViewModel map ? map.CurrentItem : ActiveTab?.CurrentItem;
    public bool IsMapActive => Tabs.Selected is MapTabViewModel;
    public string StatusFileText => IsMapActive ? CurrentItem?.Name ?? "" : ActiveTab?.CurrentText ?? "";
    public string MapCoordinateStatus => (Tabs.Selected as MapTabViewModel)?.CoordinateStatus ?? "";
    public string MapCoordinateTooltip => (Tabs.Selected as MapTabViewModel)?.CoordinateTooltip ?? "";
    public bool MapCoordinatesLoading => (Tabs.Selected as MapTabViewModel)?.IsLoadingCoordinates ?? false;
    public IEnumerable<PanelViewModel> AllPanels => TopGroup.AllPanels.Concat(BottomGroup.AllPanels);

    public event EventHandler<ThumbnailListViewModel>? FullScreenRequested;
    public event Action<IReadOnlyList<FileEntry>>? BatchRenameRequested;

    public async Task InitializeAsync()
    {
        var paths = Services.Settings.OpenTabs.Where(Directory.Exists).ToList();
        if (paths.Count == 0)
        {
            var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            paths.Add(Directory.Exists(pictures) ? pictures : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        }

        var active = Math.Clamp(Services.Settings.ActiveTab, 0, paths.Count - 1);
        var launchDirectory = _launchFilePath is null ? null : Path.GetDirectoryName(_launchFilePath);
        if (launchDirectory is not null)
        {
            paths = [launchDirectory];
            active = 0;
        }
        BrowserTabViewModel? activeTab = null;
        for (var i = 0; i < paths.Count; i++)
        {
            var tab = CreateTab();
            Tabs.Items.Add(tab);
            if (i == active)
            {
                activeTab = tab;
                await tab.NavigateAsync(paths[i], startBackgroundWork: _launchFilePath is null);
                if (_launchFilePath is not null) tab.List.SelectByPath(_launchFilePath);
            }
            else
            {
                _ = tab.NavigateAsync(paths[i], startBackgroundWork: _launchFilePath is null);
            }
        }

        Tabs.Selected = activeTab;
        StartNavigationHistory();
        if (_launchFilePath is not null)
        {
            OpenFullScreen();
            _ = EnsureExifToolAsync();
            return;
        }

        await EnsureExifToolAsync();
        if (Services.Settings.DualMonitorMode) OpenFullScreen();
    }

    public async Task OpenFolderAsync(string path, bool newTab)
    {
        if (!Directory.Exists(path))
        {
            await Services.Dialogs.ShowErrorAsync("Folder not found", $"This folder no longer exists:\n{path}");
            return;
        }

        if (newTab || ActiveTab is null)
        {
            var tab = CreateTab();
            var index = ActiveTab is null ? Tabs.Items.Count : Tabs.Items.IndexOf(ActiveTab) + 1;
            Tabs.Items.Insert(index, tab);
            Tabs.Selected = tab;
            await tab.NavigateAsync(path);
        }
        else
        {
            await ActiveTab.NavigateAsync(path);
        }
    }

    public void SelectTab(TabItemViewModel tab) => Tabs.Selected = tab;

    public void OpenPreferences()
    {
        var existing = Tabs.Items.OfType<PreferencesTabViewModel>().FirstOrDefault();
        if (existing is null)
        {
            existing = new PreferencesTabViewModel(Services);
            Tabs.Items.Add(existing);
        }

        Tabs.Selected = existing;
    }

    public void OpenMapWithoutSelection()
    {
        var map = Tabs.Items.OfType<MapTabViewModel>().FirstOrDefault();
        if (map is null)
        {
            map = new MapTabViewModel(Services);
            Tabs.Items.Add(map);
        }
        map.Deselect();
        map.UpdatePanels(Tabs.Items.OfType<BrowserTabViewModel>());
        Tabs.Selected = map;
    }

    public async Task OpenMapAsync(string path)
    {
        if (Services.ExifTool.Service is not { } service) return;
        var tags = await service.ReadAllAsync(path);
        if (!MetadataValueFormatter.TryGetPosition(tags, out var latitude, out var longitude)) return;
        var map = Tabs.Items.OfType<MapTabViewModel>().FirstOrDefault();
        if (map is null)
        {
            map = new MapTabViewModel(Services);
            Tabs.Items.Add(map);
        }
        var item = Tabs.Items.OfType<BrowserTabViewModel>()
            .SelectMany(t => t.List.Items)
            .FirstOrDefault(i => Photon.Core.IO.PathKey.Equal(i.Entry.Path, path));
        if (item is null)
        {
            var file = new FileInfo(path);
            item = new ThumbnailItemViewModel(new FileEntry(file.FullName, file.Name, file.Extension, file.Length,
                file.CreationTime, file.LastWriteTime), Services.Thumbnails);
        }
        map.Show(item, latitude, longitude);
        OnPropertyChanged(nameof(CurrentItem));
        Tabs.Selected = map;
        RefreshMapPanels();
    }

    private void SelectMapPhoto(string path, bool openFullScreen)
    {
        var map = Tabs.Items.OfType<MapTabViewModel>().FirstOrDefault();
        if (map is null) return;
        var photo = map.Photos.FirstOrDefault(p => Photon.Core.IO.PathKey.Equal(p.Path, path));
        var isCurrent = Photon.Core.IO.PathKey.Equal(map.CurrentPath, path);
        if (photo is null && !isCurrent) return;
        var item = FindThumbnailItem(path) ?? CreateLooseThumbnailItem(path);
        map.Show(item, photo?.Latitude ?? map.Latitude ?? 0, photo?.Longitude ?? map.Longitude ?? 0);
        OnPropertyChanged(nameof(CurrentItem));
        OnPropertyChanged(nameof(StatusFileText));
        Tabs.Selected = map;
        if (openFullScreen) _ = OpenMapPhotoFullScreenAsync(path);
    }

    private async Task OpenMapPhotoFullScreenAsync(string path)
    {
        var tab = Tabs.Items.OfType<BrowserTabViewModel>()
            .FirstOrDefault(t => t.List.Items.Any(i => Photon.Core.IO.PathKey.Equal(i.Entry.Path, path)));
        if (tab is null)
        {
            var map = Tabs.Items.OfType<MapTabViewModel>().FirstOrDefault();
            var wasMapSelected = ReferenceEquals(Tabs.Selected, map);
            if (Path.GetDirectoryName(path) is { } folder) await OpenFolderAsync(folder, true);
            tab = ActiveTab;
            if (wasMapSelected && map is not null) Tabs.Selected = map;
        }
        if (tab is null || IsFullScreenOpen) return;
        tab.List.SelectByPath(path);
        FullScreenRequested?.Invoke(this, tab.List);
    }

    private ThumbnailItemViewModel? FindThumbnailItem(string path) => Tabs.Items.OfType<BrowserTabViewModel>()
        .SelectMany(t => t.List.Items).FirstOrDefault(i => Photon.Core.IO.PathKey.Equal(i.Entry.Path, path));

    private ThumbnailItemViewModel CreateLooseThumbnailItem(string path)
    {
        var file = new FileInfo(path);
        return new ThumbnailItemViewModel(new FileEntry(file.FullName, file.Name, file.Extension, file.Length,
            file.CreationTime, file.LastWriteTime), Services.Thumbnails);
    }

    private void DeselectMapPhoto()
    {
        Tabs.Items.OfType<MapTabViewModel>().FirstOrDefault()?.Deselect();
        OnPropertyChanged(nameof(CurrentItem));
    }

    private void OpenMapPhotoFullScreen()
    {
        if (Tabs.Selected is not MapTabViewModel { CurrentPath: { } path }) return;
        SelectMapPhoto(path, true);
    }

    private void RefreshMapPanels() => Tabs.Items.OfType<MapTabViewModel>().FirstOrDefault()
        ?.UpdatePanels(Tabs.Items.OfType<BrowserTabViewModel>());

    public bool CanTransferThumbnails(IEnumerable<string> paths, string destination)
    {
        if (!Directory.Exists(destination)) return false;
        var files = paths.ToList();
        return files.Count > 0 && files.All(path => File.Exists(path)
            && !Photon.Core.IO.PathKey.Equal(Path.GetDirectoryName(path) ?? "", destination)
            && !File.Exists(Path.Combine(destination, Path.GetFileName(path))));
    }

    public async Task TransferThumbnailsAsync(IEnumerable<string> paths, string destination, bool move)
    {
        var files = paths.ToList();
        if (!CanTransferThumbnails(files, destination)) return;
        try
        {
            await Task.Run(() =>
            {
                foreach (var path in files)
                {
                    var target = Path.Combine(destination, Path.GetFileName(path));
                    if (move) File.Move(path, target);
                    else File.Copy(path, target);
                }
            });
        }
        catch (Exception ex)
        {
            await Services.Dialogs.ShowErrorAsync(move ? "Move files" : "Copy files", ex.Message);
        }

        await RefreshAfterTransferAsync(files, destination);
    }

    /// <summary>Copies or moves every file it can, then lists the ones that failed in one message.</summary>
    public async Task TransferFilesAsync(IEnumerable<string> paths, string destination, bool move)
    {
        var files = paths.Distinct(Photon.Core.IO.PathKey.Comparer).ToList();
        var failures = await Task.Run(() =>
        {
            var errors = new List<string>();
            foreach (var path in files)
            {
                var name = Path.GetFileName(path);
                var target = Path.Combine(destination, name);
                try
                {
                    if (Photon.Core.IO.PathKey.Equal(Path.GetDirectoryName(path) ?? "", destination))
                        throw new IOException("The file is already in this folder.");
                    if (File.Exists(target)) throw new IOException("A file with this name already exists in the destination.");
                    if (move) File.Move(path, target);
                    else File.Copy(path, target);
                }
                catch (Exception ex) { errors.Add($"{name}: {ex.Message}"); }
            }
            return errors;
        });
        await RefreshAfterTransferAsync(files, destination);
        if (failures.Count > 0)
            await Services.Dialogs.ShowErrorAsync(move ? "Move files" : "Copy files", string.Join("\n", failures));
    }

    private async Task RefreshAfterTransferAsync(IReadOnlyList<string> files, string destination)
    {
        foreach (var tab in Tabs.Items.OfType<BrowserTabViewModel>().Where(t =>
                     Photon.Core.IO.PathKey.Equal(t.Path, destination)
                     || files.Any(path => Photon.Core.IO.PathKey.Equal(t.Path, Path.GetDirectoryName(path) ?? ""))))
            await tab.RefreshAsync();
        foreach (var folder in files.Select(Path.GetDirectoryName).Append(destination).Where(p => p is not null).Distinct(Photon.Core.IO.PathKey.Comparer))
            if (await Folders.Tree.FindAsync(folder!) is { } node) await node.ReloadChildrenAsync();
    }

    public async Task<bool> DeleteFilesAsync(IEnumerable<string> paths)
    {
        var files = paths.Distinct(Photon.Core.IO.PathKey.Comparer).Where(File.Exists).ToList();
        if (files.Count == 0) return false;
        if (!await Services.Dialogs.ConfirmAsync("Move to Recycle Bin", $"Move {files.Count} selected file(s) to the recycle bin?", "Move to Recycle Bin")) return false;
        var failures = new List<string>();
        foreach (var file in files)
        {
            try { FileSystem.DeleteFile(file, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin); }
            catch (Exception ex) { failures.Add($"{Path.GetFileName(file)}: {ex.Message}"); }
        }
        foreach (var tab in Tabs.Items.OfType<BrowserTabViewModel>()
                     .Where(t => files.Any(path => Photon.Core.IO.PathKey.Equal(t.Path, Path.GetDirectoryName(path) ?? ""))))
            await tab.RefreshAsync();
        if (failures.Count > 0) await Services.Dialogs.ShowErrorAsync("Some files could not be deleted", string.Join("\n", failures));
        return failures.Count < files.Count;
    }

    private bool CopySelectedFiles()
    {
        if (ActiveTab is not { } tab) return false;
        _copiedFilePaths = tab.List.SelectedItems.Select(i => i.Entry.Path).ToArray();
        if (_copiedFilePaths.Length == 0 && tab.List.CurrentItem is { IsFolder: false } current)
            _copiedFilePaths = [current.Entry.Path];
        return _copiedFilePaths.Length > 0;
    }

    private async Task<bool> PasteFilesAsync()
    {
        if (ActiveTab is not { } tab || _copiedFilePaths.Length == 0) return false;
        var files = _copiedFilePaths.Where(File.Exists).ToList();
        var failures = new List<string>();
        foreach (var source in files)
        {
            var name = Path.GetFileName(source);
            var stem = Path.GetFileNameWithoutExtension(source);
            var extension = Path.GetExtension(source);
            var destination = Path.Combine(tab.Path, name);
            for (var copy = 1; File.Exists(destination); copy++)
                destination = Path.Combine(tab.Path, $"{stem} - Copy{(copy == 1 ? "" : $" ({copy})")}{extension}");
            try { File.Copy(source, destination); }
            catch (Exception ex) { failures.Add($"{name}: {ex.Message}"); }
        }
        await tab.RefreshAsync();
        if (failures.Count > 0) await Services.Dialogs.ShowErrorAsync("Paste files", string.Join("\n", failures));
        return true;
    }

    private void OnSettingChanged(string key)
    {
        switch (key)
        {
            case nameof(Photon.Core.Settings.AppSettings.ThumbnailWidth):
            case nameof(Photon.Core.Settings.AppSettings.ThumbnailHeight):
                foreach (var tab in Tabs.Items.OfType<BrowserTabViewModel>()) tab.List.ReloadThumbnails();
                break;
            case nameof(Photon.Core.Settings.AppSettings.CustomSortFileName):
                foreach (var tab in Tabs.Items.OfType<BrowserTabViewModel>()) _ = tab.RefreshAsync();
                break;
            case nameof(Photon.Core.Settings.AppSettings.ExifFavorites):
            case nameof(Photon.Core.Settings.AppSettings.MetadataTimestampFormat):
            case nameof(Photon.Core.Settings.AppSettings.MetadataGpsFormat):
                _exifPanel.RefreshFavorites();
                break;
        }
    }

    public void CloseTab(TabItemViewModel tab)
    {
        var index = Tabs.Items.IndexOf(tab);
        var wasSelected = ReferenceEquals(tab, Tabs.Selected);
        if (tab is MapTabViewModel map) map.Close();
        Tabs.Items.Remove(tab);
        RefreshMapPanels();
        if (wasSelected && Tabs.Items.Count > 0) Tabs.Selected = Tabs.Items[Math.Min(index, Tabs.Items.Count - 1)];
    }

    public void TogglePanel(PanelViewModel panel)
    {
        var group = TopGroup.AllPanels.Contains(panel) ? TopGroup : BottomGroup;
        if (group.IsOpen(panel)) group.SetOpen(panel, false);
        else group.Reveal(panel);
    }

    public bool IsPanelOpen(PanelViewModel panel) => TopGroup.IsOpen(panel) || BottomGroup.IsOpen(panel);

    public void OpenFullScreen()
    {
        var tab = ActiveTab ?? _lastBrowserTab;
        if (tab is null || IsFullScreenOpen || tab.List.Items.Count == 0) return;
        if (tab.List.CurrentItem is null) tab.List.MoveTo(0, false);
        FullScreenRequested?.Invoke(this, tab.List);
    }

    public void ToggleDualMonitorMode()
    {
        Services.Settings.DualMonitorMode = !Services.Settings.DualMonitorMode;
        Services.NotifyChanged(nameof(Photon.Core.Settings.AppSettings.DualMonitorMode));
    }

    public void RevealPanel(string panelId)
    {
        var panel = BottomGroup.AllPanels.FirstOrDefault(p => p.Id == panelId);
        if (panel is not null) BottomGroup.Reveal(panel);
    }

    public async Task SetExifToolPathAsync(string path)
    {
        Services.Settings.ExifToolPath = path;
        Services.ExifTool.Configure(path);
        Services.Store.Save();
        await Task.CompletedTask;
    }

    public void Shutdown()
    {
        var s = Services.Settings;
        s.OpenTabs = Tabs.Items.OfType<BrowserTabViewModel>().Select(t => t.Path).Where(p => p.Length > 0).ToList();
        s.ActiveTab = Math.Max(0, Tabs.Items.IndexOf(Tabs.Selected!));
        s.ClosedPanels = AllPanels.Where(p => !IsPanelOpen(p)).Select(p => p.Id).ToList();
        s.SelectedPanels = new Dictionary<string, string>
        {
            ["top"] = (TopGroup.Selected as PanelViewModel)?.Id ?? "",
            ["bottom"] = (BottomGroup.Selected as PanelViewModel)?.Id ?? "",
        };
        Services.Store.Save();
        Services.ExifTool.Dispose();
    }

    private async Task EnsureExifToolAsync()
    {
        if (Services.ExifTool.Service is not null) return;

        while (true)
        {
            var choice = await Services.Dialogs.ChooseAsync(
                "ExifTool not found",
                "Photon reads and writes metadata through ExifTool, but could not find it.\n\n" +
                "1. Download ExifTool from https://exiftool.org and unpack it.\n" +
                "2. Put exiftool(.exe) on your PATH, or choose its location here.\n\n" +
                "Metadata panels and date-taken sorting stay disabled until it is available.",
                "Locate exiftool...", "Continue without");
            if (choice != 0) return;

            var picked = await PickExifToolAsync();
            if (picked is null) continue;
            if (ExifToolLocator.Locate(picked) is null)
            {
                await Services.Dialogs.ShowErrorAsync("ExifTool", "That file could not be used as ExifTool.");
                continue;
            }

            await SetExifToolPathAsync(picked);
            return;
        }
    }

    public Func<Task<string?>> PickExifToolAsync { get; set; } = () => Task.FromResult<string?>(null);

    private BrowserTabViewModel CreateTab()
    {
        var tab = new BrowserTabViewModel(Services) { Title = "...", CanClose = true };
        tab.Navigated += (_, _) =>
        {
            if (ReferenceEquals(tab, ActiveTab)) _ = Folders.Tree.RevealAsync(tab.Path);
            RecordNavigationState();
        };
        tab.List.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ThumbnailListViewModel.Items))
            {
                if (Tabs.Items.OfType<MapTabViewModel>().FirstOrDefault() is { } map) map.InvalidatePanelFiles(tab);
                else RefreshMapPanels();
            }
            else if (e.PropertyName == nameof(ThumbnailListViewModel.CurrentItem)) RecordNavigationState();
        };
        tab.List.ItemActivated += (_, _) =>
        {
            if (ReferenceEquals(tab, ActiveTab)) OpenFullScreen();
        };
        return tab;
    }

    private void OnActiveTabChanged()
    {
        if (_watchedTab is not null) _watchedTab.PropertyChanged -= OnTabPropertyChanged;
        if (_watchedMapTab is not null) _watchedMapTab.PropertyChanged -= OnMapTabPropertyChanged;
        _watchedTab = ActiveTab;
        _watchedMapTab = Tabs.Selected as MapTabViewModel;
        if (_watchedMapTab is not null) _watchedMapTab.PropertyChanged += OnMapTabPropertyChanged;
        if (_watchedTab is not null) _lastBrowserTab = _watchedTab;
        if (_watchedTab is not null)
        {
            _watchedTab.PropertyChanged += OnTabPropertyChanged;
            if (_watchedTab.Path.Length > 0) _ = Folders.Tree.RevealAsync(_watchedTab.Path);
        }
        RecordNavigationState();

        OnPropertyChanged(nameof(ActiveTab));
        OnPropertyChanged(nameof(CurrentItem));
        OnPropertyChanged(nameof(IsMapActive));
        OnPropertyChanged(nameof(StatusFileText));
        OnPropertyChanged(nameof(MapCoordinateStatus));
        OnPropertyChanged(nameof(MapCoordinateTooltip));
        OnPropertyChanged(nameof(MapCoordinatesLoading));
        PrefetchCurrent();
    }

    private void OnTabPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(BrowserTabViewModel.CurrentItem)) return;
        OnPropertyChanged(nameof(CurrentItem));
        OnPropertyChanged(nameof(StatusFileText));
        PrefetchCurrent();
    }

    private void OnMapTabPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MapTabViewModel.CurrentItem))
        {
            OnPropertyChanged(nameof(CurrentItem));
            OnPropertyChanged(nameof(StatusFileText));
            RecordNavigationState();
        }
        if (e.PropertyName is nameof(MapTabViewModel.CoordinateStatus) or nameof(MapTabViewModel.CoordinateTooltip)
            or nameof(MapTabViewModel.IsLoadingCoordinates))
        {
            OnPropertyChanged(nameof(MapCoordinateStatus));
            OnPropertyChanged(nameof(MapCoordinateTooltip));
            OnPropertyChanged(nameof(MapCoordinatesLoading));
        }
    }

    private void OnPanelHistoryChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TabSet.Selected)) RecordNavigationState();
    }

    private void StartNavigationHistory()
    {
        _navigationHistory.Clear();
        _navigationHistory.Add(CaptureNavigationState());
        _navigationIndex = 0;
        _navigationHistoryReady = true;
    }

    private NavigationState CaptureNavigationState()
    {
        var tab = Tabs.Selected;
        var folder = tab is BrowserTabViewModel browser ? browser.Path : null;
        var photo = tab switch
        {
            BrowserTabViewModel browserTab => browserTab.CurrentItem?.Entry.Path,
            MapTabViewModel map => map.CurrentPath,
            _ => null,
        };
        return new NavigationState(tab, folder, photo, (TopGroup.Selected as PanelViewModel)?.Id,
            (BottomGroup.Selected as PanelViewModel)?.Id,
            AllPanels.Where(IsPanelOpen).Select(p => p.Id).Order(StringComparer.Ordinal).ToArray());
    }

    private void RecordNavigationState()
    {
        if (!_navigationHistoryReady || _restoringNavigation || _historyCaptureQueued) return;
        _historyCaptureQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _historyCaptureQueued = false;
            if (!_navigationHistoryReady || _restoringNavigation) return;
            var state = CaptureNavigationState();
            if (_navigationIndex >= 0 && StatesEqual(_navigationHistory[_navigationIndex], state)) return;
            if (_navigationIndex + 1 < _navigationHistory.Count)
                _navigationHistory.RemoveRange(_navigationIndex + 1, _navigationHistory.Count - _navigationIndex - 1);
            _navigationHistory.Add(state);
            if (_navigationHistory.Count > 100) _navigationHistory.RemoveAt(0);
            _navigationIndex = _navigationHistory.Count - 1;
        }, DispatcherPriority.Background);
    }

    private static bool StatesEqual(NavigationState a, NavigationState b) =>
        ReferenceEquals(a.Tab, b.Tab) && NullablePathEquals(a.FolderPath, b.FolderPath) && NullablePathEquals(a.PhotoPath, b.PhotoPath)
        && a.TopPanel == b.TopPanel && a.BottomPanel == b.BottomPanel && a.OpenPanels.SequenceEqual(b.OpenPanels);

    private static bool NullablePathEquals(string? a, string? b) => a is null ? b is null : b is not null && PathKey.Equal(a, b);

    private bool BeginHistoryNavigation(int direction)
    {
        if (_restoringNavigation) return true;
        if (_navigationIndex + direction < 0 || _navigationIndex + direction >= _navigationHistory.Count) return false;
        _ = NavigateHistoryAsync(direction);
        return true;
    }

    private async Task<bool> NavigateHistoryAsync(int direction)
    {
        var target = _navigationIndex + direction;
        if (!_navigationHistoryReady || _restoringNavigation || target < 0 || target >= _navigationHistory.Count) return false;
        _navigationIndex = target;
        var state = _navigationHistory[target];
        _restoringNavigation = true;
        try
        {
            var tab = state.Tab;
            if (tab is not null && !Tabs.Items.Contains(tab)) return false;
            if (tab is BrowserTabViewModel browser && state.FolderPath is { Length: > 0 } folder
                && !PathKey.Equal(browser.Path, folder))
                await browser.NavigateAsync(folder);
            if (tab is MapTabViewModel map)
            {
                Tabs.Selected = map;
                if (state.PhotoPath is { Length: > 0 } photo) await OpenMapAsync(photo);
                else map.Deselect();
            }
            else
            {
                Tabs.Selected = tab;
                if (tab is BrowserTabViewModel active)
                {
                    if (state.PhotoPath is { Length: > 0 } photo) active.List.SelectByPath(photo);
                    else active.List.DeselectAll();
                }
            }
            RestorePanelState(state);
            return true;
        }
        finally
        {
            _restoringNavigation = false;
            _historyCaptureQueued = false;
        }
    }

    private void RestorePanelState(NavigationState state)
    {
        foreach (var panel in AllPanels)
            (TopGroup.AllPanels.Contains(panel) ? TopGroup : BottomGroup).SetOpen(panel, state.OpenPanels.Contains(panel.Id));
        TopGroup.Selected = TopGroup.AllPanels.FirstOrDefault(p => p.Id == state.TopPanel && TopGroup.IsOpen(p));
        BottomGroup.Selected = BottomGroup.AllPanels.FirstOrDefault(p => p.Id == state.BottomPanel && BottomGroup.IsOpen(p));
    }

    private void PrefetchCurrent()
    {
        _prefetchCts?.Cancel();
        if (IsFullScreenOpen || CurrentItem is not { IsVideo: false, IsFolder: false } item) return;
        var cts = _prefetchCts = new CancellationTokenSource();
        _ = PrefetchAsync(item, cts.Token);
    }

    private async Task PrefetchAsync(ThumbnailItemViewModel item, CancellationToken ct)
    {
        try
        {
            await Task.Delay(150, ct);
            if (IsFullScreenOpen || ct.IsCancellationRequested) return;
            Services.ViewImages.Trim([item.Entry.Path]);
            await Services.ViewImages.GetAsync(item.Entry);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void RestorePanels()
    {
        var s = Services.Settings;
        foreach (var p in AllPanels.Where(p => s.ClosedPanels.Contains(p.Id)).ToList())
            (TopGroup.AllPanels.Contains(p) ? TopGroup : BottomGroup).SetOpen(p, false);

        TopGroup.Selected = Pick(TopGroup, s.SelectedPanels.GetValueOrDefault("top"), Folders.Id);
        BottomGroup.Selected = Pick(BottomGroup, s.SelectedPanels.GetValueOrDefault("bottom"), "exif");

        static TabItemViewModel? Pick(PanelGroupViewModel g, string? saved, string fallback) =>
            g.Items.OfType<PanelViewModel>().FirstOrDefault(p => p.Id == saved)
            ?? g.Items.OfType<PanelViewModel>().FirstOrDefault(p => p.Id == fallback)
            ?? g.Items.FirstOrDefault();
    }

    private void RegisterCommands()
    {
        var h = Services.Hotkeys;
        h.Register(Commands.RenameFolder, Contexts.Folders, () =>
        {
            if (Folders.Tree.Selected is { IsPlaceholder: false } n) _ = Actions.RenameAsync(n.Path);
        });
        h.Register(Commands.RenameFolder, Contexts.Favorites, () =>
        {
            if (Favorites.SelectedPath is { } p) _ = Actions.RenameAsync(p);
        });
        h.Register(Commands.RenameFile, Contexts.Thumbnails, () =>
        {
            if (ActiveTab is not { } t) return;
            var selected = t.List.SelectedItems.Where(i => !i.IsFolder).Select(i => i.Entry).ToList();
            if (selected.Count > 1) BatchRenameRequested?.Invoke(selected);
            else _ = t.RenameCurrentFileAsync();
        });
        h.Register(Commands.ToggleTag, Contexts.Thumbnails, () =>
        {
            if (ActiveTab?.List.CurrentItem is not { IsFolder: false } item) return false;
            _ = ActiveTab.List.ToggleTagAsync(item);
            return true;
        });
        h.Register(Commands.FocusCurrentFolder, Contexts.Thumbnails, () =>
        {
            if (ActiveTab is not { Path.Length: > 0 } tab) return false;
            TopGroup.Reveal(Folders);
            _ = Folders.Tree.RevealAsync(tab.Path);
            return true;
        });
        h.Register(Commands.DeleteFiles, Contexts.Thumbnails, () =>
        {
            if (ActiveTab is not { } tab) return false;
            var files = tab.List.SelectedItems.Select(i => i.Entry.Path).ToList();
            if (files.Count == 0 && tab.List.CurrentItem is { IsFolder: false } current) files.Add(current.Entry.Path);
            _ = DeleteFilesAsync(files);
            return true;
        });
        h.Register(Commands.CopyFiles, Contexts.Thumbnails, CopySelectedFiles);
        h.Register(Commands.PasteFiles, Contexts.Thumbnails, () =>
        {
            if (ActiveTab is null || _copiedFilePaths.Length == 0) return false;
            _ = PasteFilesAsync();
            return true;
        });
        h.Register(Commands.HistoryBack, Contexts.Global, () => BeginHistoryNavigation(-1));
        h.Register(Commands.HistoryForward, Contexts.Global, () => BeginHistoryNavigation(1));
        h.Register(Commands.Refresh, Contexts.Global, () =>
        {
            if (ActiveTab is { } t) _ = t.RefreshAsync();
            if (Folders.Tree.Selected is { } n) _ = n.ReloadChildrenAsync();
        });
        h.Register(Commands.OpenPreferences, Contexts.Global, OpenPreferences);
        h.Register(Commands.OpenViewer, Contexts.Thumbnails, OpenFullScreen);
        h.Register(Commands.OpenViewer, Contexts.Map, OpenMapPhotoFullScreen);
        h.Register(Commands.ToggleDualMonitor, Contexts.Thumbnails, ToggleDualMonitorMode);
        h.Register(Commands.ToggleDualMonitor, Contexts.FullScreen, ToggleDualMonitorMode);
        h.Register(Commands.SelectAll, Contexts.Thumbnails, () => ActiveTab?.List.SelectAll());
        h.Register(Commands.NewTab, Contexts.Global, () =>
        {
            var path = ActiveTab is { Path.Length: > 0 } t ? t.Path : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            _ = OpenFolderAsync(path, true);
        });
        h.Register(Commands.CloseTab, Contexts.Global, () =>
        {
            if (Tabs.Selected is { } t) CloseTab(t);
        });
        h.Register(Commands.PanelInfo, Contexts.Thumbnails, () => BottomGroup.Reveal(_infoPanel));
        h.Register(Commands.PanelExif, Contexts.Thumbnails, () => BottomGroup.Reveal(_exifPanel));
        h.Register(Commands.PanelHistogram, Contexts.Thumbnails, () => BottomGroup.Reveal(_histogramPanel));
        h.Register(Commands.PanelPreview, Contexts.Thumbnails, () => BottomGroup.Reveal(BottomGroup.AllPanels.OfType<PreviewPanelViewModel>().First()));
        h.Register(Commands.PanelInfo, Contexts.Map, () => BottomGroup.Reveal(_infoPanel));
        h.Register(Commands.PanelExif, Contexts.Map, () => BottomGroup.Reveal(_exifPanel));
        h.Register(Commands.PanelHistogram, Contexts.Map, () => BottomGroup.Reveal(_histogramPanel));
        h.Register(Commands.PanelPreview, Contexts.Map, () => BottomGroup.Reveal(BottomGroup.AllPanels.OfType<PreviewPanelViewModel>().First()));
        h.Register(Commands.VideoPlayPause, Contexts.Video, () => Services.ActiveVideo?.TogglePlay());
        h.Register(Commands.VideoPlayPause, Contexts.Thumbnails, () =>
        {
            if (Services.ActiveVideo is not { } video) return false;
            video.TogglePlay();
            return true;
        });
        h.Register(Commands.VideoSeekBack, Contexts.Video, () => Services.ActiveVideo?.SeekBy(-5));
        h.Register(Commands.VideoSeekForward, Contexts.Video, () => Services.ActiveVideo?.SeekBy(5));
        h.Register(Commands.VideoStepBack, Contexts.Video, () => Services.ActiveVideo?.StepBackCommand.Execute(null));
        h.Register(Commands.VideoStepForward, Contexts.Video, () => Services.ActiveVideo?.StepForwardCommand.Execute(null));
        h.Register(Commands.VideoVolumeUp, Contexts.Video, () => Services.ActiveVideo?.ChangeVolume(5));
        h.Register(Commands.VideoVolumeDown, Contexts.Video, () => Services.ActiveVideo?.ChangeVolume(-5));
        h.Register(Commands.VideoMute, Contexts.Video, () => Services.ActiveVideo?.ToggleMuteCommand.Execute(null));
        h.Register(Commands.NextTab, Contexts.Global, () => StepTab(1));
        h.Register(Commands.PrevTab, Contexts.Global, () => StepTab(-1));
        h.Register(Commands.ParentFolder, Contexts.Global, () =>
        {
            if (ActiveTab is { } t) _ = t.GoUpAsync();
        });
    }

    private void StepTab(int delta)
    {
        if (Tabs.Items.Count < 2 || Tabs.Selected is null) return;
        var i = (Tabs.Items.IndexOf(Tabs.Selected) + delta + Tabs.Items.Count) % Tabs.Items.Count;
        Tabs.Selected = Tabs.Items[i];
    }

    private async Task OnFolderRenamedAsync(string oldPath, string newPath)
    {
        foreach (var tab in Tabs.Items.OfType<BrowserTabViewModel>().ToList())
        {
            var remapped = FavoritesService.Reparent(tab.Path, oldPath, newPath);
            if (remapped != tab.Path) await tab.NavigateAsync(remapped);
        }

        if (Path.GetDirectoryName(oldPath) is { } parent && await Folders.Tree.FindAsync(parent) is { } node)
            await node.ReloadChildrenAsync();
        if (ActiveTab is { Path.Length: > 0 } active) await Folders.Tree.RevealAsync(active.Path);
    }

    private async Task OnFolderCreatedAsync(string parent, string created)
    {
        if (await Folders.Tree.FindAsync(parent) is { } node)
        {
            await node.ReloadChildrenAsync();
            node.IsExpanded = true;
        }

        await Folders.Tree.RevealAsync(created);
    }
}
