using CommunityToolkit.Mvvm.ComponentModel;
using Photon.App.Services;
using Photon.Core.IO;
using Photon.Core.Metadata;

namespace Photon.App.ViewModels;

public sealed partial class MainViewModel : ViewModelBase, ICurrentFileSource
{
    private readonly ExifPanelViewModel _exifPanel;
    private readonly InfoPanelViewModel _infoPanel;
    private readonly HistogramPanelViewModel _histogramPanel;
    private CancellationTokenSource? _prefetchCts;
    private bool _isFullScreenOpen;
    private BrowserTabViewModel? _watchedTab;

    public MainViewModel(AppServices services)
    {
        Services = services;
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
        _exifPanel = new ExifPanelViewModel(this, services.ExifTool, () => services.Settings.ExifFavorites);
        BottomGroup = new PanelGroupViewModel([previewPanel, _infoPanel, _exifPanel, _histogramPanel]);
        services.SettingsChanged += OnSettingChanged;

        RestorePanels();
        Tabs.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TabSet.Selected)) OnActiveTabChanged();
        };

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
                Preview.StopVideo();
                return;
            }

            Preview.Invalidate();
            PrefetchCurrent();
        }
    }

    public BrowserTabViewModel? ActiveTab => Tabs.Selected as BrowserTabViewModel;
    public ThumbnailItemViewModel? CurrentItem => ActiveTab?.CurrentItem;
    public IEnumerable<PanelViewModel> AllPanels => TopGroup.AllPanels.Concat(BottomGroup.AllPanels);

    public event EventHandler<ThumbnailListViewModel>? FullScreenRequested;

    public async Task InitializeAsync()
    {
        var paths = Services.Settings.OpenTabs.Where(Directory.Exists).ToList();
        if (paths.Count == 0)
        {
            var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            paths.Add(Directory.Exists(pictures) ? pictures : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        }

        var active = Math.Clamp(Services.Settings.ActiveTab, 0, paths.Count - 1);
        BrowserTabViewModel? activeTab = null;
        for (var i = 0; i < paths.Count; i++)
        {
            var tab = CreateTab();
            Tabs.Items.Add(tab);
            if (i == active) activeTab = tab;
            _ = tab.NavigateAsync(paths[i]);
        }

        Tabs.Selected = activeTab;
        await EnsureExifToolAsync();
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

    private void OnSettingChanged(string key)
    {
        switch (key)
        {
            case nameof(Photon.Core.Settings.AppSettings.ThumbnailWidth):
            case nameof(Photon.Core.Settings.AppSettings.ThumbnailHeight):
                foreach (var tab in Tabs.Items.OfType<BrowserTabViewModel>()) tab.List.ReloadThumbnails();
                break;
            case nameof(Photon.Core.Settings.AppSettings.ExifFavorites):
                _exifPanel.RefreshFavorites();
                break;
        }
    }

    public void CloseTab(TabItemViewModel tab)
    {
        var index = Tabs.Items.IndexOf(tab);
        var wasSelected = ReferenceEquals(tab, Tabs.Selected);
        Tabs.Items.Remove(tab);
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
        if (ActiveTab is not { } tab || IsFullScreenOpen || tab.List.Items.Count == 0) return;
        if (tab.List.CurrentItem is null) tab.List.MoveTo(0, false);
        FullScreenRequested?.Invoke(this, tab.List);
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
        _watchedTab = ActiveTab;
        if (_watchedTab is not null)
        {
            _watchedTab.PropertyChanged += OnTabPropertyChanged;
            if (_watchedTab.Path.Length > 0) _ = Folders.Tree.RevealAsync(_watchedTab.Path);
        }

        OnPropertyChanged(nameof(ActiveTab));
        OnPropertyChanged(nameof(CurrentItem));
        PrefetchCurrent();
    }

    private void OnTabPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(BrowserTabViewModel.CurrentItem)) return;
        OnPropertyChanged(nameof(CurrentItem));
        PrefetchCurrent();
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
            if (ActiveTab is { } t) _ = t.RenameCurrentFileAsync();
        });
        h.Register(Commands.Refresh, Contexts.Global, () =>
        {
            if (ActiveTab is { } t) _ = t.RefreshAsync();
            if (Folders.Tree.Selected is { } n) _ = n.ReloadChildrenAsync();
        });
        h.Register(Commands.OpenViewer, Contexts.Thumbnails, OpenFullScreen);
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
