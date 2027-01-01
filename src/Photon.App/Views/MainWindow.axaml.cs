using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Photon.App.Controls;
using Photon.App.Services;
using Photon.App.ViewModels;

namespace Photon.App.Views;

public partial class MainWindow : Window
{
    private MainViewModel? _vm;
    private FullScreenWindow? _activeViewer;
    private FullScreenWindow? _dualViewer;
    private Avalonia.PixelRect? _mainScreenBounds;
    private Avalonia.PixelRect? _viewerScreenBounds;

    public MainWindow()
    {
        InitializeComponent();
        Focusable = true;
        AddHandler(KeyDownEvent, OnKeyDownTunnel, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnKeyDownBubble, RoutingStrategies.Bubble);
        AddHandler(PointerPressedEvent, OnPointerPressedTunnel, RoutingStrategies.Tunnel);
        AddHandler(GotFocusEvent, OnGotFocus, RoutingStrategies.Bubble);
        MainTabs.CloseRequested += (_, tab) => _vm?.CloseTab(tab);
        Opened += async (_, _) =>
        {
            _mainScreenBounds = Screens.ScreenFromWindow(this)?.Bounds;
            FitToScreen();
            if (_vm is null) return;
            _vm.Services.DisplayScaling = RenderScaling;
            _vm.Services.ApplySettings();
            if (Screens.ScreenFromWindow(this) is { } screen)
                _vm.Services.ViewImages.MaxDimension = Math.Max(2048, Math.Max(screen.Bounds.Width, screen.Bounds.Height));
            ScalingChanged += (_, _) =>
            {
                _vm.Services.DisplayScaling = RenderScaling;
                _vm.Services.ApplySettings();
            };
            if (_vm.Tabs.Items.Count == 0) await _vm.InitializeAsync();
        };
        PositionChanged += OnMainPositionChanged;
        Closing += (_, _) => SaveLayout();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not MainViewModel vm) return;
        _vm = vm;
        vm.FullScreenRequested += (_, list) =>
        {
            ShowFullScreen(vm, list, this);
        };
        vm.BatchRenameRequested += files => _ = ShowBatchRenameAsync(vm, files);
        vm.Services.SettingsChanged += OnSettingsChanged;
        vm.Services.MainPanelRequested += vm.RevealPanel;
        vm.PickExifToolAsync = PickExifToolAsync;

        var s = vm.Services.Settings;
        Width = s.WindowWidth;
        Height = s.WindowHeight;
        if (s.WindowMaximized) WindowState = WindowState.Maximized;
        Body.ColumnDefinitions[0].Width = new GridLength(Math.Max(240, s.LeftPanelWidth));
        if (Body.Children[0] is Grid left) left.RowDefinitions[0].Height = new GridLength(Math.Max(120, s.LeftTopHeight));
    }

    private void FitToScreen()
    {
        if (WindowState != WindowState.Normal || Screens.ScreenFromWindow(this) is not { } screen) return;
        var area = screen.WorkingArea;
        var maxW = area.Width / screen.Scaling;
        var maxH = area.Height / screen.Scaling;
        Width = Math.Min(Width, maxW * 0.94);
        Height = Math.Min(Height, maxH * 0.88);
        Position = new Avalonia.PixelPoint(
            area.X + (int)((area.Width - Width * screen.Scaling) / 2),
            area.Y + (int)((area.Height - Height * screen.Scaling) / 2));
    }

    private async Task<string?> PickExifToolAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Locate exiftool",
            AllowMultiple = false,
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    private void SaveLayout()
    {
        if (_vm is null) return;
        var s = _vm.Services.Settings;
        s.WindowMaximized = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal)
        {
            s.WindowWidth = Width;
            s.WindowHeight = Height;
        }

        s.LeftPanelWidth = Body.ColumnDefinitions[0].ActualWidth;
        if (Body.Children[0] is Grid left) s.LeftTopHeight = left.RowDefinitions[0].ActualHeight;
    }

    private void OnKeyDownTunnel(object? sender, KeyEventArgs e)
    {
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (_vm is null || IsTyping(focused)) return;
        var current = _vm.CurrentItem is { IsFolder: false } item ? item.Entry : null;
        if (ExternalApplicationRunner.TryHandle(_vm.Services, current, _vm.ActiveTab?.List.CurrentIndex ?? 0,
                _vm.ActiveTab?.List.TotalCount ?? (current is null ? 0 : 1), e))
        {
            e.Handled = true;
            return;
        }
        var hotkeys = _vm.Services.Hotkeys;
        _vm.Services.Hotkeys.TryHandle(e, HotkeyContext.Resolve(focused as Avalonia.Visual) ?? hotkeys.CurrentContext);
    }

    // A key the focused control did not use falls through to the other contexts of the window.
    private void OnKeyDownBubble(object? sender, KeyEventArgs e)
    {
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (_vm is null || e.Handled || IsTyping(focused)) return;
        string[] contexts = _vm.Tabs.Selected switch
        {
            MapTabViewModel => [Contexts.Map, Contexts.Folders, Contexts.Favorites],
            BrowserTabViewModel => [Contexts.Thumbnails, Contexts.Folders, Contexts.Favorites],
            _ => [Contexts.Folders, Contexts.Favorites],
        };
        _vm.Services.Hotkeys.TryHandle(e, contexts);
    }

    private static bool IsTyping(IInputElement? focused) =>
        focused is TextBox or ShortcutChip { DataContext: ShortcutCard { IsEditing: true } };

    // Clicking outside a text box takes the keyboard back from it, so shortcuts work again.
    private void OnPointerPressedTunnel(object? sender, PointerPressedEventArgs e)
    {
        var focus = TopLevel.GetTopLevel(this)?.FocusManager;
        if (focus?.GetFocusedElement() is not TextBox box) return;
        if (e.Source is Avalonia.Visual source && (ReferenceEquals(source, box) || box.IsVisualAncestorOf(source))) return;
        Focus();
    }

    private void OnGotFocus(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        _vm.Services.Hotkeys.CurrentContext = HotkeyContext.Resolve(e.Source as Avalonia.Visual) ?? Contexts.Global;
    }

    private void OnPreferences(object? sender, RoutedEventArgs e) => _vm?.OpenPreferences();

    private void OnMap(object? sender, RoutedEventArgs e) => _vm?.OpenMapWithoutSelection();

    private void OnPhotoDiff(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var tab = _vm.ActiveTab;
        var selected = tab?.List.SelectedItems.Select(i => i.Entry).Take(2).ToList() ?? [];
        var folder = tab?.Path ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        new ImageCompareWindow(_vm.Services, selected.ElementAtOrDefault(0), selected.ElementAtOrDefault(1), folder).Show(this);
    }

    private void OnCompress(object? sender, RoutedEventArgs e)
    {
        if (_vm?.ActiveTab is not { } tab) return;
        var files = tab.List.SelectedItems.Select(i => i.Entry).ToList();
        if (files.Count == 0) files = tab.List.Items.Where(i => !i.IsFolder).Select(i => i.Entry).ToList();
        if (files.Count == 0) return;
        new CompressionWindow(_vm.Services, files).Show(this);
    }

    private async void OnBatchRename(object? sender, RoutedEventArgs e)
    {
        if (_vm?.ActiveTab is not { } tab) return;
        var files = tab.List.SelectedItems.Select(i => i.Entry).ToList();
        if (files.Count == 0) files = tab.List.Items.Select(i => i.Entry).ToList();
        if (files.Count == 0) return;
        await ShowBatchRenameAsync(_vm, files);
    }

    private async Task ShowBatchRenameAsync(MainViewModel vm, IReadOnlyList<Photon.Core.IO.FileEntry> files)
    {
        var renamed = await new BatchRenameWindow(vm.Services, files).ShowAsync(this);
        if (renamed && vm.ActiveTab is { } tab) await tab.RefreshAsync();
    }

    private void OnSynchronization(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var paths = _vm.Tabs.Items.OfType<BrowserTabViewModel>().Select(t => t.Path).Where(p => p.Length > 0).ToList();
        var left = paths.ElementAtOrDefault(0);
        var right = paths.ElementAtOrDefault(1);
        new SyncWindow(_vm.Services, left, right).Show(this);
    }

    private async void OnTimezoneEditor(object? sender, RoutedEventArgs e)
    {
        if (_vm?.ActiveTab is not { } tab) return;
        var files = tab.List.Items.Select(i => i.Entry).ToList();
        if (files.Count == 0) return;

        if (_vm.Services.ExifTool.Service is null)
        {
            await _vm.Services.Dialogs.ShowErrorAsync("Time zone editor", "ExifTool was not found. Set its path in the preferences first.");
            return;
        }

        var editor = new TimezoneEditorWindow(_vm.Services, files);
        editor.OpenFileRequested += entry =>
        {
            tab.List.SelectByPath(entry.Path);
            ShowFullScreen(_vm, tab.List, editor);
        };
        await editor.ShowAsync(this);
    }

    private void OnSettingsChanged(string key)
    {
        if (key != nameof(Photon.Core.Settings.AppSettings.DualMonitorMode) || _vm is null) return;
        if (_vm.Services.Settings.DualMonitorMode)
        {
            _activeViewer?.EnterDualMonitorMode();
            if (_vm.IsFullScreenOpen && _activeViewer is not null)
                MoveViewerToOtherScreen(_activeViewer, this);
            else if (!_vm.IsFullScreenOpen) _vm.OpenFullScreen();
        }
        else
        {
            var viewer = _dualViewer;
            _dualViewer = null;
            viewer?.Close();
        }
    }

    private void OnMainPositionChanged(object? sender, EventArgs e)
    {
        var current = Screens.ScreenFromWindow(this)?.Bounds;
        if (current is null) return;
        if (_mainScreenBounds is { } previous && previous != current.Value
            && _vm?.Services.Settings.DualMonitorMode == true && _dualViewer is { } viewer
            && Screens.ScreenFromWindow(viewer)?.Bounds == current)
            MoveViewerToBounds(viewer, previous);
        _mainScreenBounds = current;
    }

    private void ShowFullScreen(MainViewModel vm, ThumbnailListViewModel list, Window owner)
    {
        if (vm.IsFullScreenOpen) return;
        var fullScreen = new FullScreenViewModel(vm.Services, list);
        var window = new FullScreenWindow(fullScreen, vm.Services, owner,
            open => vm.IsFullScreenOpen = open);
        _activeViewer = window;
        if (vm.Services.Settings.DualMonitorMode) MoveViewerToOtherScreen(window, owner);
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_activeViewer, window)) _activeViewer = null;
            if (ReferenceEquals(_dualViewer, window)) _dualViewer = null;
        };
        window.PositionChanged += (_, _) => OnViewerPositionChanged(window);
        window.Opened += (_, _) => _viewerScreenBounds = Screens.ScreenFromWindow(window)?.Bounds;

        window.Show(owner);
    }

    private void MoveViewerToOtherScreen(FullScreenWindow window, Window owner)
    {
        var current = owner.Screens.ScreenFromWindow(owner);
        var other = owner.Screens.All.FirstOrDefault(s => current is null || s.Bounds != current.Bounds);
        if (other is null) return;
        MoveViewerToBounds(window, other.Bounds);
        _dualViewer = window;
    }

    private void OnViewerPositionChanged(FullScreenWindow window)
    {
        var current = Screens.ScreenFromWindow(window)?.Bounds;
        if (current is null) return;
        if (_viewerScreenBounds is { } previous && previous != current.Value
            && _vm?.Services.Settings.DualMonitorMode == true && Screens.ScreenFromWindow(this)?.Bounds == current)
            MoveMainToBounds(previous);
        _viewerScreenBounds = current;
    }

    private void MoveMainToBounds(Avalonia.PixelRect bounds)
    {
        var state = WindowState;
        WindowState = WindowState.Normal;
        Position = new Avalonia.PixelPoint(bounds.X, bounds.Y);
        if (state == WindowState.Maximized) WindowState = WindowState.Maximized;
    }

    private static void MoveViewerToBounds(FullScreenWindow window, Avalonia.PixelRect bounds)
    {
        window.WindowState = WindowState.Normal;
        window.Position = new Avalonia.PixelPoint(bounds.X, bounds.Y);
        window.WindowState = WindowState.FullScreen;
    }

    private void OnToolsMenuOpening(object? sender, EventArgs e)
    {
        if (_vm is null) return;
        PanelsMenu.Items.Clear();
        foreach (var panel in _vm.AllPanels)
        {
            var p = panel;
            var item = new MenuItem
            {
                Header = p.Title,
                ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = _vm.IsPanelOpen(p),
            };
            item.Click += (_, _) => _vm.TogglePanel(p);
            PanelsMenu.Items.Add(item);
        }
    }
}

