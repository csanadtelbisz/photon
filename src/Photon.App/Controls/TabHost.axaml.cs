using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Photon.App.ViewModels;

namespace Photon.App.Controls;

public partial class TabHost : UserControl
{
    public static readonly StyledProperty<object?> HeaderContentProperty =
        AvaloniaProperty.Register<TabHost, object?>(nameof(HeaderContent));

    public TabHost()
    {
        InitializeComponent();
    }

    public object? HeaderContent
    {
        get => GetValue(HeaderContentProperty);
        set => SetValue(HeaderContentProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == HeaderContentProperty) HeaderHost.Content = HeaderContent;
    }

    public event EventHandler<TabItemViewModel>? CloseRequested;

    private void OnHeaderPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { DataContext: TabItemViewModel tab } || DataContext is not TabSet set) return;
        var props = e.GetCurrentPoint(this).Properties;
        if (props.IsMiddleButtonPressed && tab.CanClose)
            CloseRequested?.Invoke(this, tab);
        else if (props.IsLeftButtonPressed)
            set.Selected = tab;
    }

    private void OnCloseClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: TabItemViewModel tab })
            CloseRequested?.Invoke(this, tab);
        e.Handled = true;
    }
}
