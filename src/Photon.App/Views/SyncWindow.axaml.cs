using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Photon.App.Services;
using Photon.App.ViewModels;
using Photon.Core.IO;

namespace Photon.App.Views;

public partial class SyncWindow : Window
{
    private readonly AppServices? _services;
    private readonly SyncViewModel? _vm;
    private bool _viewerOpen;

    public SyncWindow()
    {
        InitializeComponent();
    }

    public SyncWindow(AppServices services, string? leftPath, string? rightPath)
        : this()
    {
        _services = services;
        _vm = new SyncViewModel(services, leftPath, rightPath)
        {
            PickFolderAsync = PickFolderAsync,
            ConfirmAsync = (title, message) => services.Dialogs.ConfirmAsync(title, message),
        };
        DataContext = _vm;

        RowList.ContainerPrepared += OnContainerPrepared;
        RowList.ContainerClearing += OnContainerClearing;
        Closed += (_, _) => _vm.Dispose();
        Opened += async (_, _) =>
        {
            if (Directory.Exists(leftPath) && Directory.Exists(rightPath)) await _vm.CompareAsync();
        };
    }

    private static SyncRowViewModel? Row(object? sender) =>
        (sender as Control)?.DataContext as SyncRowViewModel;

    private void OnContainerPrepared(object? sender, ContainerPreparedEventArgs e)
    {
        if (e.Container.DataContext is SyncRowViewModel row) row.Attach();
    }

    private void OnContainerClearing(object? sender, ContainerClearingEventArgs e)
    {
        if (e.Container.DataContext is SyncRowViewModel row) row.Detach();
    }

    private async Task<string?> PickFolderAsync(string start)
    {
        var options = new FolderPickerOpenOptions { Title = "Choose folder", AllowMultiple = false };
        if (!string.IsNullOrWhiteSpace(start) && Directory.Exists(start))
        {
            try { options.SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(start); }
            catch { }
        }

        var folders = await StorageProvider.OpenFolderPickerAsync(options);
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    private async void OnPickLeft(object? sender, RoutedEventArgs e)
    {
        if (_vm is not null) await _vm.PickLeftAsync();
    }

    private async void OnPickRight(object? sender, RoutedEventArgs e)
    {
        if (_vm is not null) await _vm.PickRightAsync();
    }

    // Per-row actions -------------------------------------------------------

    private async void OnCopyLtr(object? sender, RoutedEventArgs e)
    {
        if (_vm is not null && Row(sender) is { } r) await _vm.CopyRowAsync(r, SyncViewModel.Direction.LeftToRight);
    }

    private async void OnCopyRtl(object? sender, RoutedEventArgs e)
    {
        if (_vm is not null && Row(sender) is { } r) await _vm.CopyRowAsync(r, SyncViewModel.Direction.RightToLeft);
    }

    private async void OnMetaLtr(object? sender, RoutedEventArgs e)
    {
        if (_vm is not null && Row(sender) is { } r) await _vm.MetadataRowAsync(r, SyncViewModel.Direction.LeftToRight);
    }

    private async void OnMetaRtl(object? sender, RoutedEventArgs e)
    {
        if (_vm is not null && Row(sender) is { } r) await _vm.MetadataRowAsync(r, SyncViewModel.Direction.RightToLeft);
    }

    private void OnCompareImage(object? sender, RoutedEventArgs e)
    {
        if (_services is not null && Row(sender) is { Left: { } l, Right: { } r })
            new ImageCompareWindow(_services, l, r, Path.GetDirectoryName(l.Path)).Show(this);
    }

    private async void OnCompareMetadata(object? sender, RoutedEventArgs e)
    {
        if (_services is null || Row(sender) is not { Left: { } l, Right: { } r }) return;
        if (_services.ExifTool.Service is not { } exif)
        {
            await _services.Dialogs.ShowErrorAsync("ExifTool unavailable",
                "Metadata can only be compared when ExifTool is configured.");
            return;
        }

        new MetadataCompareWindow(exif, l, r).Show(this);
    }

    // Bottom bar ------------------------------------------------------------

    private async void OnCopyAllLtr(object? sender, RoutedEventArgs e)
    {
        if (_vm is not null) await _vm.CopyAllAsync(SyncViewModel.Direction.LeftToRight);
    }

    private async void OnCopyAllRtl(object? sender, RoutedEventArgs e)
    {
        if (_vm is not null) await _vm.CopyAllAsync(SyncViewModel.Direction.RightToLeft);
    }

    private async void OnMetaAllLtr(object? sender, RoutedEventArgs e)
    {
        if (_vm is not null) await _vm.MetadataAllAsync(SyncViewModel.Direction.LeftToRight);
    }

    private async void OnMetaAllRtl(object? sender, RoutedEventArgs e)
    {
        if (_vm is not null) await _vm.MetadataAllAsync(SyncViewModel.Direction.RightToLeft);
    }

    // Double-click opens the full screen viewer for one side ----------------

    private void OnLeftThumbDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (Row(sender) is { } r) OpenViewer(SideEntries(left: true), r.Left?.Path);
    }

    private void OnRightThumbDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (Row(sender) is { } r) OpenViewer(SideEntries(left: false), r.Right?.Path);
    }

    private List<FileEntry> SideEntries(bool left)
    {
        if (_vm is null) return [];
        return _vm.Rows
            .Select(r => left ? r.Left : r.Right)
            .Where(e => e is not null)
            .Select(e => e!)
            .ToList();
    }

    private void OpenViewer(List<FileEntry> entries, string? path)
    {
        if (_services is null || _viewerOpen || path is null || entries.Count == 0) return;

        var list = new ThumbnailListViewModel(_services);
        list.LoadEntries(entries);
        list.SelectByPath(path);

        var window = new FullScreenWindow(new FullScreenViewModel(_services, list), _services, this,
            open => _viewerOpen = open);
        window.Show(this);
    }
}
