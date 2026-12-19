using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Photon.App.Controls;
using Photon.App.Services;
using Photon.App.ViewModels;

namespace Photon.App.Views;

public partial class FullScreenWindow : Window
{
    private const double StripTriggerHeight = 48;
    private const double PanelTriggerWidth = 10;
    private const double HudTriggerSize = 60;
    private const double HudHideWidth = 520;
    private const double HudHideHeight = 100;

    private readonly FullScreenViewModel? _vm;
    private readonly AppServices? _services;
    private readonly DispatcherTimer _barTimer = new() { Interval = TimeSpan.FromSeconds(2.5) };

    public FullScreenWindow()
    {
        InitializeComponent();
    }

    public FullScreenWindow(FullScreenViewModel vm, AppServices services, Window owner, Action<bool>? openChanged = null)
        : this()
    {
        _vm = vm;
        _services = services;
        DataContext = vm;
        openChanged?.Invoke(true);
        _barTimer.Tick += OnBarTimer;
        SizeChanged += (_, e) => VideoBarHost.Width = Math.Max(320, e.NewSize.Width * 0.8);

        Position = owner.Position;
        RegisterCommands();

        AddHandler(KeyDownEvent, OnKeyDownTunnel, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, OnPointerMovedTunnel, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerWheelChangedEvent, OnWheelTunnel, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        PointerExited += (_, e) =>
        {
            var p = e.GetPosition(this);
            if (new Rect(Bounds.Size).Contains(p)) return;
            HideOverlays();
        };

        Zoom.ViewChanged += (_, _) => vm.ZoomPercent = Zoom.ZoomPercent;
        Zoom.HigherResolutionNeeded += async (_, _) => await vm.LoadFullResolutionAsync();
        vm.FileChanged += (_, _) => Zoom.ResetView();

        Opened += async (_, _) =>
        {
            WindowState = WindowState.FullScreen;
            var screen = Screens.ScreenFromWindow(this);
            if (screen is not null)
                vm.MaxDimension = Math.Max(2048, Math.Max(screen.Bounds.Width, screen.Bounds.Height));
            Zoom.Focus();
            await vm.LoadCurrentAsync();
        };

        Closed += (_, _) =>
        {
            _barTimer.Stop();
            openChanged?.Invoke(false);
            vm.Dispose();
        };

        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FullScreenViewModel.IsStripVisible) && vm.IsStripVisible)
                Dispatcher.UIThread.Post(() => Strip.ScrollToCurrent(), DispatcherPriority.Loaded);
            else if (e.PropertyName == nameof(FullScreenViewModel.IsVideoBarVisible) && vm.IsVideoBarVisible && !_barTimer.IsEnabled)
                _barTimer.Start();
        };
    }

    private void RegisterCommands()
    {
        var h = _services!.Hotkeys;
        var c = Contexts.FullScreen;
        h.Register(Commands.ViewerNext, c, () => _vm!.Next());
        h.Register(Commands.ViewerPrev, c, () => _vm!.Previous());
        h.Register(Commands.ViewerFirst, c, () => _vm!.First());
        h.Register(Commands.ViewerLast, c, () => _vm!.Last());
        h.Register(Commands.ViewerZoomIn, c, () => Zoom.ZoomBy(1.25));
        h.Register(Commands.ViewerZoomOut, c, () => Zoom.ZoomBy(0.8));
        h.Register(Commands.ViewerFit, c, () => Zoom.ZoomToFit());
        h.Register(Commands.ViewerActual, c, () => Zoom.ZoomToActual());
        h.Register(Commands.ViewerInfo, c, () => _vm!.ToggleHud());
        h.Register(Commands.ViewerShowInfo, c, () => _vm!.ShowInfoPanel());
        h.Register(Commands.ViewerShowExif, c, () => _vm!.ShowExifPanel());
        h.Register(Commands.ViewerShowHistogram, c, () => _vm!.ShowHistogramPanel());
        h.Register(Commands.ViewerClose, c, Close);
    }

    private void OnKeyDownTunnel(object? sender, KeyEventArgs e)
    {
        if (_vm is null || FocusManager?.GetFocusedElement() is TextBox) return;
        if (_vm.IsVideo) _services!.Hotkeys.TryHandle(e, Contexts.Video, Contexts.FullScreen);
        else _services!.Hotkeys.TryHandle(e, Contexts.FullScreen);
    }

    private void OnPointerMovedTunnel(object? sender, PointerEventArgs e)
    {
        if (_vm is null || Zoom.IsDragging) return;
        var p = e.GetPosition(this);

        if (!_vm.IsHudHover)
        {
            if (p.X < HudTriggerSize && p.Y < HudTriggerSize) _vm.IsHudHover = true;
        }
        else if (p.X > HudHideWidth || p.Y > HudHideHeight)
        {
            _vm.IsHudHover = false;
        }

        if (!_vm.IsStripVisible)
        {
            if (p.Y >= Bounds.Height - StripTriggerHeight) _vm.IsStripVisible = true;
        }
        else if (p.Y < Bounds.Height - StripHost.Bounds.Height)
        {
            _vm.IsStripVisible = false;
        }

        if (!_vm.IsPanelVisible)
        {
            if (p.X >= Bounds.Width - PanelTriggerWidth) _vm.IsPanelVisible = true;
        }
        else if (!_vm.IsPanelPinned && p.X < Bounds.Width - PanelHost.Bounds.Width)
        {
            _vm.IsPanelVisible = false;
        }

        if (_vm.IsVideo) ShowVideoBar(p);
    }

    private void ShowVideoBar(Point pointer)
    {
        _vm!.IsVideoBarVisible = true;
        _barTimer.Stop();
        if (!VideoBarHost.Bounds.Contains(pointer)) _barTimer.Start();
    }

    private void OnBarTimer(object? sender, EventArgs e)
    {
        _barTimer.Stop();
        if (_vm is null) return;
        if (VideoBarHost.IsPointerOver)
        {
            _barTimer.Start();
            return;
        }

        _vm.IsVideoBarVisible = false;
    }

    private void OnWheelTunnel(object? sender, PointerWheelEventArgs e)
    {
        if (_vm is null) return;
        var source = e.Source as Visual;
        if (source?.FindAncestorOfType<ZoomPanControl>(true) is null && source?.FindAncestorOfType<VideoSurface>(true) is null) return;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && !_vm.IsVideo)
            Zoom.ZoomBy(e.Delta.Y > 0 ? 1.15 : 1 / 1.15, e.GetPosition(Zoom));
        else if (e.Delta.Y > 0)
            _vm.Previous();
        else if (e.Delta.Y < 0)
            _vm.Next();
        e.Handled = true;
    }

    private void HideOverlays()
    {
        if (_vm is null || Zoom.IsDragging) return;
        _vm.IsStripVisible = false;
        _vm.IsPanelVisible = false;
        _vm.IsHudHover = false;
    }
}
