using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Photon.App.ViewModels;

namespace Photon.App.Controls;

public partial class VideoControlsBar : UserControl
{
    public VideoControlsBar()
    {
        InitializeComponent();
        SeekBar.AddHandler(PointerPressedEvent, OnSeekPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        SeekBar.AddHandler(PointerReleasedEvent, OnSeekReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        SeekBar.PointerCaptureLost += (_, _) => SetScrubbing(false);
    }

    private void OnSeekPressed(object? sender, PointerPressedEventArgs e) => SetScrubbing(true);

    private void OnSeekReleased(object? sender, PointerReleasedEventArgs e) => SetScrubbing(false);

    private void SetScrubbing(bool value)
    {
        if (DataContext is VideoPlayerViewModel vm) vm.IsScrubbing = value;
    }
}
