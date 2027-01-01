using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Photon.App.Controls;
using Photon.App.Services;
using Photon.App.ViewModels;
using Photon.Core.IO;

namespace Photon.App.Views;

public partial class ImageCompareWindow : Window
{
    private readonly ViewImageService _images = new();
    private PhotoDiffViewModel? _viewModel;
    private bool _syncing;

    public ImageCompareWindow()
    {
        InitializeComponent();
        HookView(LeftZoom, RightZoom);
        HookView(RightZoom, LeftZoom);
        LeftZoom.HigherResolutionNeeded += (_, _) => _ = LoadFullAsync(true);
        RightZoom.HigherResolutionNeeded += (_, _) => _ = LoadFullAsync(false);
        Closed += (_, _) =>
        {
            _images.Clear();
            _viewModel?.Left.Video?.Dispose();
            _viewModel?.Right.Video?.Dispose();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (e.Key == Key.Space && e.Source is not TextBox)
            {
                var left = _viewModel?.Left.Video;
                var right = _viewModel?.Right.Video;
                if (left is null && right is null) return;
                var play = !(left?.IsPlaying == true || right?.IsPlaying == true);
                left?.SetPlaying(play);
                right?.SetPlaying(play);
                e.Handled = true;
            }
            else if (e.Key is Key.D0 or Key.NumPad0)
            {
                LeftZoom.ZoomToFit();
                RightZoom.ZoomToFit();
                e.Handled = true;
            }
            else if (e.Key is Key.D1 or Key.NumPad1)
            {
                LeftZoom.ZoomToActual();
                RightZoom.ZoomToActual();
                e.Handled = true;
            }
        };
    }

    public ImageCompareWindow(AppServices services, FileEntry? left = null, FileEntry? right = null, string? folder = null)
        : this()
    {
        _viewModel = new PhotoDiffViewModel(services);
        DataContext = _viewModel;
        _viewModel.Left.PropertyChanged += (_, e) => OnSideChanged(true, e.PropertyName);
        _viewModel.Right.PropertyChanged += (_, e) => OnSideChanged(false, e.PropertyName);
        LeftThumbs.DataContext = _viewModel.Left.Thumbnails;
        RightThumbs.DataContext = _viewModel.Right.Thumbnails;
        Opened += async (_, _) =>
        {
            await Task.WhenAll(_viewModel.Left.InitializeAsync(left?.Path ?? folder),
                _viewModel.Right.InitializeAsync(right?.Path ?? folder));
            if (_viewModel.Left.Photo is { } l) await LoadSideAsync(true, l);
            if (_viewModel.Right.Photo is { } r) await LoadSideAsync(false, r);
        };
    }

    private void HookView(ZoomPanControl zoom, ZoomPanControl other)
    {
        zoom.ViewChanged += (_, _) =>
        {
            ZoomText.Text = $"{zoom.ZoomPercent:0}%";
            if (_syncing) return;
            _syncing = true;
            try
            {
                var view = zoom.GetView();
                other.SetView(view.Fit, view.Relative, view.Pan);
            }
            finally { _syncing = false; }
        };
        zoom.PointerWheelChanged += (_, e) =>
        {
            zoom.ZoomBy(e.Delta.Y > 0 ? 1.15 : 1 / 1.15, e.GetPosition(zoom));
            e.Handled = true;
        };
    }

    private void OnSideChanged(bool left, string? property)
    {
        if (property is not (nameof(PhotoDiffSideViewModel.Photo) or nameof(PhotoDiffSideViewModel.Video)) || _viewModel is null) return;
        var side = left ? _viewModel.Left : _viewModel.Right;
        var entry = side.Photo;
        var zoom = left ? LeftZoom : RightZoom;
        if (entry is null || side.IsVideo)
        {
            zoom.Source = null;
            zoom.SourceSize = default;
            zoom.ZoomToFit();
        }
        else _ = LoadSideAsync(left, entry);
    }

    private async Task LoadSideAsync(bool left, FileEntry entry)
    {
        var image = await _images.GetAsync(entry);
        if (image is null) return;
        var current = left ? _viewModel?.Left.Photo : _viewModel?.Right.Photo;
        if (current is null || !PathKey.Equal(current.Path, entry.Path)) return;
        var zoom = left ? LeftZoom : RightZoom;
        zoom.SourceSize = new Size(image.SourceWidth, image.SourceHeight);
        zoom.Source = image.Bitmap;
        zoom.ZoomToFit();
    }

    private async Task LoadFullAsync(bool left)
    {
        var entry = left ? _viewModel?.Left.Photo : _viewModel?.Right.Photo;
        if (entry is null) return;
        var full = await _images.LoadFullAsync(entry);
        var current = left ? _viewModel?.Left.Photo : _viewModel?.Right.Photo;
        if (full is null || current is null || !PathKey.Equal(current.Path, entry.Path)) return;
        var zoom = left ? LeftZoom : RightZoom;
        zoom.SourceSize = new Size(full.SourceWidth, full.SourceHeight);
        zoom.Source = full.Bitmap;
    }

    private async void OnLeftPathKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || _viewModel is null) return;
        e.Handled = true;
        await _viewModel.Left.OpenPathAsync(LeftPathBox.Text ?? "");
    }

    private async void OnRightPathKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || _viewModel is null) return;
        e.Handled = true;
        await _viewModel.Right.OpenPathAsync(RightPathBox.Text ?? "");
    }

    private async void OnLeftRemove(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is not null) await _viewModel.Left.RemovePhotoAsync();
    }

    private async void OnRightRemove(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is not null) await _viewModel.Right.RemovePhotoAsync();
    }

    private void OnFit(object? sender, RoutedEventArgs e) => LeftZoom.ZoomToFit();
    private void OnActual(object? sender, RoutedEventArgs e) => LeftZoom.ZoomToActual();
}
