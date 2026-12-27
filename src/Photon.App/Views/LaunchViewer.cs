using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Photon.App.Controls;
using Photon.App.Services;
using Photon.App.ViewModels;

namespace Photon.App.Views;

/// <summary>
/// Opens the full screen viewer for a file passed on the command line without building the main
/// window first. The main window is created only when the user leaves the viewer with F.
/// </summary>
internal sealed class LaunchViewer(IClassicDesktopStyleApplicationLifetime desktop, MainViewModel vm)
{
    private bool _opened;

    public async void Start()
    {
        vm.Services.MainWindowOpen = false;
        vm.FullScreenRequested += OnFullScreenRequested;
        await Dispatcher.UIThread.InvokeAsync(vm.InitializeAsync);
        if (!_opened) ShowMain(null);
    }

    private async void OnFullScreenRequested(object? sender, ThumbnailListViewModel list)
    {
        if (_opened) return;
        _opened = true;
        var services = vm.Services;
        var fullScreen = new FullScreenViewModel(services, list);
        var window = new FullScreenWindow(fullScreen, services, null, open => vm.IsFullScreenOpen = open);
        window.SetLaunchFileMode(() => ShowMain(list), () => desktop.Shutdown());
        window.ShowInTaskbar = true;

        var screen = (OperatingSystem.IsWindows() ? LaunchScreen.Find(window.Screens.All) : null) ?? window.Screens.Primary;
        if (screen is not null)
        {
            services.DisplayScaling = screen.Scaling;
            services.ApplySettings();
            var max = Math.Max(2048, Math.Max(screen.Bounds.Width, screen.Bounds.Height));
            services.ViewImages.MaxDimension = max;
            fullScreen.MaxDimension = max;
            window.WindowState = WindowState.Normal;
            window.Width = screen.Bounds.Width / screen.Scaling;
            window.Height = screen.Bounds.Height / screen.Scaling;
            window.Position = screen.Bounds.Position;
            window.WindowState = WindowState.FullScreen;
        }

        await fullScreen.LoadCurrentAsync();
        window.Show();
    }

    private void ShowMain(ThumbnailListViewModel? list)
    {
        vm.FullScreenRequested -= OnFullScreenRequested;
        vm.Services.MainWindowOpen = true;
        var main = new MainWindow { DataContext = vm };
        desktop.MainWindow = main;
        main.Show();
        main.Activate();

        var tab = vm.Tabs.Items.OfType<BrowserTabViewModel>().FirstOrDefault(t => list is null || ReferenceEquals(t.List, list));
        if (tab is null) return;
        vm.Tabs.Selected = tab;
        if (vm.LaunchFilePath is { } path) tab.List.SelectByPath(path);
        Dispatcher.UIThread.Post(() =>
        {
            var view = main.MainTabs.GetVisualDescendants().OfType<BrowserTab>()
                .FirstOrDefault(v => ReferenceEquals(v.DataContext, tab));
            view?.FocusThumbnails();
        }, DispatcherPriority.Loaded);
    }
}
