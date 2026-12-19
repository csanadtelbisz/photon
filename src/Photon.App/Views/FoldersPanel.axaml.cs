using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using Photon.App.Controls;
using Photon.App.ViewModels;

namespace Photon.App.Views;

public partial class FoldersPanel : UserControl
{
    public FoldersPanel()
    {
        InitializeComponent();
        Tree.AddHandler(PointerPressedEvent, OnPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Tree.KeyUp += OnKeyUp;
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

    private static bool PathEquals(string? a, string? b) => Photon.Core.IO.PathKey.Equal(a, b);
}

