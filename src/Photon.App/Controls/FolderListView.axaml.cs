using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Photon.App.ViewModels;

namespace Photon.App.Controls;

public partial class FolderListView : UserControl
{
    public static readonly StyledProperty<IEnumerable<FolderRow>?> ItemsProperty =
        AvaloniaProperty.Register<FolderListView, IEnumerable<FolderRow>?>(nameof(Items));

    public static readonly StyledProperty<FolderRow?> SelectedItemProperty =
        AvaloniaProperty.Register<FolderListView, FolderRow?>(nameof(SelectedItem), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public FolderListView()
    {
        InitializeComponent();
        List.AddHandler(PointerPressedEvent, OnPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        List.SelectionChanged += (_, _) => SelectedItem = List.SelectedItem as FolderRow;
    }

    public IEnumerable<FolderRow>? Items
    {
        get => GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    public FolderRow? SelectedItem
    {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ItemsProperty) List.ItemsSource = Items;
        else if (change.Property == SelectedItemProperty && !ReferenceEquals(List.SelectedItem, SelectedItem))
            List.SelectedItem = SelectedItem;
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var main = MainVm.Of(this);
        var row = ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(true))?.DataContext as FolderRow;
        if (main is null || row is null) return;

        var props = e.GetCurrentPoint(List).Properties;
        if (props.IsRightButtonPressed)
        {
            List.SelectedItem = row;
            FolderContextMenu.Show(List, row.Path, main);
            e.Handled = true;
        }
        else if (props.IsLeftButtonPressed && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            _ = main.OpenFolderAsync(row.Path, true);
            e.Handled = true;
        }
        else if (props.IsLeftButtonPressed)
        {
            _ = main.OpenFolderAsync(row.Path, false);
        }
    }
}
