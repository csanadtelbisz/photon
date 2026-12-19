using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Photon.App.ViewModels;
using Photon.Core.IO;

namespace Photon.App.Views;

public partial class BrowserTab : UserControl
{
    public BrowserTab()
    {
        InitializeComponent();
    }

    private BrowserTabViewModel? Tab => DataContext as BrowserTabViewModel;

    private void OnRefresh(object? sender, RoutedEventArgs e) => _ = Tab?.RefreshAsync();

    private void OnUp(object? sender, RoutedEventArgs e) => _ = Tab?.GoUpAsync();

    private void OnToggleFavorite(object? sender, RoutedEventArgs e) => Tab?.ToggleFavorite();

    private void OnSortDirection(object? sender, RoutedEventArgs e) => Tab?.ToggleSortDirection();

    private void OnPathGotFocus(object? sender, RoutedEventArgs e) => PathBox.SelectAll();

    private async void OnPathKeyDown(object? sender, KeyEventArgs e)
    {
        if (Tab is not { } tab) return;
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await tab.CommitPathTextAsync();
            Thumbs.Focus();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            tab.PathText = tab.Path;
            Thumbs.Focus();
        }
    }

    private void OnSortClicked(object? sender, RoutedEventArgs e)
    {
        if (Tab is not { } tab || sender is not Control anchor) return;

        var items = new List<Control>();
        foreach (var field in Enum.GetValues<SortField>())
        {
            var f = field;
            var item = new MenuItem
            {
                Header = SortLabels.For(f),
                ToggleType = MenuItemToggleType.Radio,
                GroupName = "sort",
                IsChecked = tab.List.SortField == f,
            };
            item.Click += (_, _) => tab.SetSortField(f);
            items.Add(item);
        }

        new ContextMenu { ItemsSource = items, Placement = Avalonia.Controls.PlacementMode.BottomEdgeAlignedLeft }.Open(anchor);
    }
}

