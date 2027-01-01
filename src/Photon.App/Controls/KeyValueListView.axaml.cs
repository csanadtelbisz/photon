using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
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
        AddHandler(PointerPressedEvent, OnRowPointerPressed, RoutingStrategies.Tunnel, true);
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

    private void OnRowPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var row = (e.Source as Visual)?.FindAncestorOfType<Grid>(true)?.DataContext as KeyValueRow;
        if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed && row is { IsItem: true })
        {
            var anchor = e.Source as Control ?? this;
            var menu = new ContextMenu
            {
                ItemsSource = new Control[]
                {
                    CopyItem("Copy tag", row.Key),
                    CopyItem("Copy value", row.Value),
                },
            };
            menu.Open(anchor);
            e.Handled = true;
            return;
        }

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || row is not { IsGps: true }) return;
        GpsRowClicked?.Invoke(this, (row, e.KeyModifiers.HasFlag(KeyModifiers.Control)));
        e.Handled = true;
    }

    private MenuItem CopyItem(string header, string value)
    {
        var item = new MenuItem { Header = header };
        item.Click += async (_, _) =>
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is not null) await clipboard.SetTextAsync(value);
        };
        return item;
    }

}
