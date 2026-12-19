using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Photon.App.ViewModels;

namespace Photon.App.Controls;

public partial class KeyValueListView : UserControl
{
    public static readonly StyledProperty<IEnumerable<KeyValueRow>?> RowsProperty =
        AvaloniaProperty.Register<KeyValueListView, IEnumerable<KeyValueRow>?>(nameof(Rows));

    public KeyValueListView()
    {
        InitializeComponent();
    }

    public event EventHandler<KeyValueRow>? ToggleRowClicked;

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
}
