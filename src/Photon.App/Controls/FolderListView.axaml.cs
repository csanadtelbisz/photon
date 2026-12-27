using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Photon.App.ViewModels;

namespace Photon.App.Controls;

public partial class FolderListView : UserControl
{
    private readonly DispatcherTimer _dropClearTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    public static readonly StyledProperty<IEnumerable<FolderRow>?> ItemsProperty =
        AvaloniaProperty.Register<FolderListView, IEnumerable<FolderRow>?>(nameof(Items));

    public static readonly StyledProperty<FolderRow?> SelectedItemProperty =
        AvaloniaProperty.Register<FolderListView, FolderRow?>(nameof(SelectedItem), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public FolderListView()
    {
        InitializeComponent();
        _dropClearTimer.Tick += (_, _) => ClearDropTarget();
        List.AddHandler(PointerPressedEvent, OnPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        List.SelectionChanged += (_, _) => SelectedItem = List.SelectedItem as FolderRow;
        DragDrop.AddDragOverHandler(List, OnDragOver);
        DragDrop.AddDragLeaveHandler(List, OnDragLeave);
        DragDrop.AddDropHandler(List, OnDrop);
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

    private FolderRow? _dropTarget;

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var row = ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(true))?.DataContext as FolderRow;
        var paths = ThumbnailDragData.Read(e);
        var main = MainVm.Of(this);
        if (row is null || paths is null || main is null || !main.CanTransferThumbnails(paths, row.Path))
        {
            e.DragEffects = DragDropEffects.None;
            _dropClearTimer.Start();
            return;
        }
        _dropClearTimer.Stop();
        if (_dropTarget is not null && !ReferenceEquals(_dropTarget, row)) _dropTarget.IsDropTarget = false;
        _dropTarget = row;
        row.IsDropTarget = true;
        e.DragEffects = e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? DragDropEffects.Move : DragDropEffects.Copy;
        e.Handled = true;
    }

    private void OnDragLeave(object? sender, DragEventArgs e) => _dropClearTimer.Start();

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        var row = ((e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(true))?.DataContext as FolderRow;
        var paths = ThumbnailDragData.Read(e);
        var main = MainVm.Of(this);
        if (row is null || paths is null || main is null) return;
        var move = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        e.DragEffects = move ? DragDropEffects.Move : DragDropEffects.Copy;
        await main.TransferThumbnailsAsync(paths, row.Path, move);
        ClearDropTarget();
        e.Handled = true;
    }

    private void ClearDropTarget()
    {
        _dropClearTimer.Stop();
        if (_dropTarget is not null) _dropTarget.IsDropTarget = false;
        _dropTarget = null;
    }
}
