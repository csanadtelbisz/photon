using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Photon.App.Controls;
using Photon.App.Services;
using Photon.App.ViewModels;

namespace Photon.App.Views;

public partial class MainWindow : Window
{
    private MainViewModel? _vm;

    public MainWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDownTunnel, RoutingStrategies.Tunnel);
        AddHandler(GotFocusEvent, OnGotFocus, RoutingStrategies.Bubble);
        MainTabs.CloseRequested += (_, tab) => _vm?.CloseTab(tab);
        Opened += async (_, _) =>
        {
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
            await _vm.InitializeAsync();
        };
        Closing += (_, _) => SaveLayout();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not MainViewModel vm) return;
        _vm = vm;
        vm.FullScreenRequested += (_, list) =>
        {
            var window = new FullScreenWindow(new FullScreenViewModel(vm.Services, list), vm.Services, this, open => vm.IsFullScreenOpen = open);
            window.Show(this);
        };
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
        if (_vm is null || focused is TextBox or ShortcutChip { DataContext: ShortcutCard { IsEditing: true } }) return;
        _vm.Services.Hotkeys.TryHandle(e, _vm.Services.Hotkeys.CurrentContext);
    }

    private void OnGotFocus(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        _vm.Services.Hotkeys.CurrentContext = HotkeyContext.Resolve(e.Source as Avalonia.Visual) ?? Contexts.Global;
    }

    private void OnPreferences(object? sender, RoutedEventArgs e) => _vm?.OpenPreferences();

    private async void OnBatchRename(object? sender, RoutedEventArgs e)
    {
        if (_vm?.ActiveTab is not { } tab) return;
        var files = tab.List.SelectedItems.Select(i => i.Entry).ToList();
        if (files.Count == 0) files = tab.List.Items.Select(i => i.Entry).ToList();
        if (files.Count == 0) return;

        var renamed = await new BatchRenameWindow(_vm.Services, files).ShowAsync(this);
        if (renamed) await tab.RefreshAsync();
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

        await new TimezoneEditorWindow(_vm.Services, files).ShowAsync(this);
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

