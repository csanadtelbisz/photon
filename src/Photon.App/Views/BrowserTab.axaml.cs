using Avalonia.Controls;
using Avalonia.Input;
using Avalonia;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Photon.App.Controls;
using Photon.App.ViewModels;
using Photon.Core.IO;

namespace Photon.App.Views;

public partial class BrowserTab : UserControl
{
    private readonly DispatcherTimer _dropClearTimer = new() { Interval = TimeSpan.FromMilliseconds(160) };
    private string? _validationKey;
    private bool _validationResult;
    private IBrush? _normalHeaderBackground;
    private bool _headerDropTarget;

    public BrowserTab()
    {
        InitializeComponent();
        _normalHeaderBackground = Header.Background;
        DragDrop.SetAllowDrop(Header, true);
        DragDrop.AddDragOverHandler(Header, OnHeaderDragOver);
        DragDrop.AddDragLeaveHandler(Header, OnHeaderDragLeave);
        DragDrop.AddDropHandler(Header, OnHeaderDrop);
        DragDrop.SetAllowDrop(this, true);
        DragDrop.AddDragOverHandler(this, OnHeaderDragOver);
        DragDrop.AddDragLeaveHandler(this, OnHeaderDragLeave);
        DragDrop.AddDropHandler(this, OnHeaderDrop);
        _dropClearTimer.Tick += (_, _) => SetHeaderDropTarget(false);
    }

    private BrowserTabViewModel? Tab => DataContext as BrowserTabViewModel;

    private void OnHeaderDragOver(object? sender, DragEventArgs e)
    {
        var paths = ThumbnailDragData.Read(e);
        var main = MainVm.Of(this);
        if (paths is null || main is null || Tab is not { } tab || !CanTransfer(paths, tab.Path, main))
        {
            e.DragEffects = DragDropEffects.None;
            _dropClearTimer.Start();
            return;
        }
        _dropClearTimer.Stop();
        SetHeaderDropTarget(true);
        e.DragEffects = e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? DragDropEffects.Move : DragDropEffects.Copy;
        e.Handled = true;
    }

    private void OnHeaderDragLeave(object? sender, DragEventArgs e) => _dropClearTimer.Start();

    private async void OnHeaderDrop(object? sender, DragEventArgs e)
    {
        var paths = ThumbnailDragData.Read(e);
        var main = MainVm.Of(this);
        if (paths is null || main is null || Tab is not { } tab) return;
        var move = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        e.DragEffects = move ? DragDropEffects.Move : DragDropEffects.Copy;
        await main.TransferThumbnailsAsync(paths, tab.Path, move);
        SetHeaderDropTarget(false);
        e.Handled = true;
    }

    private bool CanTransfer(string[] paths, string destination, MainViewModel main)
    {
        var key = destination + "\0" + string.Join("\0", paths);
        if (key == _validationKey) return _validationResult;
        _validationKey = key;
        return _validationResult = main.CanTransferThumbnails(paths, destination);
    }

    private void SetHeaderDropTarget(bool active)
    {
        if (_headerDropTarget == active) return;
        _headerDropTarget = active;
        Header.Background = active ? new SolidColorBrush(Color.FromArgb(70, 30, 144, 255)) : _normalHeaderBackground;
    }

    public void FocusThumbnails() => Thumbs.Focus();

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

    private void OnFilterClicked(object? sender, RoutedEventArgs e)
    {
        if (Tab is not { } tab || sender is not Control anchor) return;
        var list = tab.List;

        MenuItem Toggle(string header, Func<bool> get, Action<bool> set)
        {
            var item = new MenuItem { Header = header, ToggleType = MenuItemToggleType.CheckBox, IsChecked = get() };
            item.Click += (_, _) => set(!get());
            return item;
        }

        new ContextMenu
        {
            ItemsSource = new Control[]
            {
                Toggle("Photos", () => list.ShowPhotos, v => list.ShowPhotos = v),
                Toggle("Videos", () => list.ShowVideos, v => list.ShowVideos = v),
                new Separator(),
                Toggle("Tagged", () => list.ShowTagged, v => list.ShowTagged = v),
                Toggle("Untagged", () => list.ShowUntagged, v => list.ShowUntagged = v),
            },
            Placement = Avalonia.Controls.PlacementMode.BottomEdgeAlignedLeft,
        }.Open(anchor);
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

