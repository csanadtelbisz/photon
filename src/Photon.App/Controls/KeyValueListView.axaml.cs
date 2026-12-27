using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Photon.App.ViewModels;

namespace Photon.App.Controls;

public partial class KeyValueListView : UserControl
{
    public static readonly StyledProperty<IEnumerable<KeyValueRow>?> RowsProperty =
        AvaloniaProperty.Register<KeyValueListView, IEnumerable<KeyValueRow>?>(nameof(Rows));

    public KeyValueListView()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, OnGpsPointerPressed, RoutingStrategies.Tunnel, true);
    }

    public event EventHandler<KeyValueRow>? ToggleRowClicked;
    public event EventHandler<(KeyValueRow Row, bool Control)>? GpsRowClicked;

    public IEnumerable<KeyValueRow>? Rows
    {
        get => GetValue(RowsProperty);
        set => SetValue(RowsProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == RowsProperty) List.ItemsSource = Rows;
    }

    private void OnToggleRowPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: KeyValueRow row } && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            ToggleRowClicked?.Invoke(this, row);
            e.Handled = true;
        }
    }

    private void OnGpsPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var row = (e.Source as Visual)?.FindAncestorOfType<Grid>(true)?.DataContext as KeyValueRow;
        if (row is { IsGps: true })
        {
            GpsRowClicked?.Invoke(this, (row, e.KeyModifiers.HasFlag(KeyModifiers.Control)));
            e.Handled = true;
        }
    }
}
