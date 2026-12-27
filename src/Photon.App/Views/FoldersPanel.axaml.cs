using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Photon.App.Controls;
using Photon.App.ViewModels;

namespace Photon.App.Views;

public partial class FoldersPanel : UserControl
{
    private readonly DispatcherTimer _dropClearTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };

    public FoldersPanel()
    {
        InitializeComponent();
        _dropClearTimer.Tick += (_, _) => ClearDropTarget();
        Tree.AddHandler(PointerPressedEvent, OnPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Tree.KeyUp += OnKeyUp;
        DragDrop.AddDragOverHandler(Tree, OnDragOver);
        DragDrop.AddDragLeaveHandler(Tree, OnDragLeave);
        DragDrop.AddDropHandler(Tree, OnDrop);
    }

    private static FolderNodeViewModel? NodeAt(Visual? source)
    {
        var item = source?.FindAncestorOfType<TreeViewItem>(true);
        return item?.DataContext as FolderNodeViewModel;
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var main = MainVm.Of(this);
        var source = e.Source as Visual;
        if (main is null || source?.FindAncestorOfType<ToggleButton>(true) is not null) return;
        if (NodeAt(source) is not { IsPlaceholder: false } node) return;

        var props = e.GetCurrentPoint(Tree).Properties;
        if (props.IsRightButtonPressed)
        {
            main.Folders.Tree.Selected = node;
            FolderContextMenu.Show(Tree, node.Path, main);
            e.Handled = true;
        }
        else if (props.IsLeftButtonPressed && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            _ = main.OpenFolderAsync(node.Path, true);
            e.Handled = true;
        }
        else if (props.IsLeftButtonPressed)
        {
            node.IsExpanded = true;
            if (!ReferenceEquals(main.Folders.Tree.Selected, node)) main.Folders.Tree.Selected = node;
            if (!PathEquals(main.ActiveTab?.Path, node.Path))
                _ = main.OpenFolderAsync(node.Path, false);
        }
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown or Key.Enter)) return;
        if (Tree.SelectedItem is not FolderNodeViewModel { IsPlaceholder: false } node) return;
        var main = MainVm.Of(this);
        if (main is not null && !PathEquals(main.ActiveTab?.Path, node.Path))
            _ = main.OpenFolderAsync(node.Path, false);
    }

    private FolderNodeViewModel? _dropTarget;

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var target = NodeAt(e.Source as Visual);
        var paths = ThumbnailDragData.Read(e);
        var main = MainVm.Of(this);
        if (target is null || target.IsPlaceholder || paths is null || main is null || !main.CanTransferThumbnails(paths, target.Path))
        {
            e.DragEffects = DragDropEffects.None;
            _dropClearTimer.Start();
            return;
        }
        _dropClearTimer.Stop();
        if (_dropTarget is not null && !ReferenceEquals(_dropTarget, target)) _dropTarget.IsDropTarget = false;
        _dropTarget = target;
        target.IsDropTarget = true;
        e.DragEffects = e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? DragDropEffects.Move : DragDropEffects.Copy;
        e.Handled = true;
    }

    private void OnDragLeave(object? sender, DragEventArgs e) => _dropClearTimer.Start();

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        var target = NodeAt(e.Source as Visual);
        var paths = ThumbnailDragData.Read(e);
        var main = MainVm.Of(this);
        if (target is null || paths is null || main is null) return;
        var move = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        e.DragEffects = move ? DragDropEffects.Move : DragDropEffects.Copy;
        await main.TransferThumbnailsAsync(paths, target.Path, move);
        ClearDropTarget();
        e.Handled = true;
    }

    private void ClearDropTarget()
    {
        _dropClearTimer.Stop();
        if (_dropTarget is not null) _dropTarget.IsDropTarget = false;
        _dropTarget = null;
    }

    private static bool PathEquals(string? a, string? b) => Photon.Core.IO.PathKey.Equal(a, b);
}

