using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Photon.App.Controls;
using Photon.App.Services;
using Photon.Core.IO;

namespace Photon.App.Views;

public partial class ImageCompareWindow : Window
{
    private readonly ViewImageService _images = new();
    private readonly List<ViewImage> _owned = new();
    private bool _syncing;

    public ImageCompareWindow()
    {
        InitializeComponent();
    }

    public ImageCompareWindow(FileEntry left, FileEntry right)
        : this()
    {
        LeftTitle.Text = left.Name;
        RightTitle.Text = right.Name;
        Title = $"Compare images: {left.Name} / {right.Name}";

        Hook(LeftZoom, RightZoom, left);
        Hook(RightZoom, LeftZoom, right);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
        Closed += (_, _) =>
        {
            _images.Clear();
            foreach (var o in _owned) o.DisposeLater();
        };
        Opened += async (_, _) =>
        {
            await Task.WhenAll(Load(LeftZoom, LeftMessage, left), Load(RightZoom, RightMessage, right));
            LeftZoom.ZoomToFit();
        };
    }

    private void Hook(ZoomPanControl zoom, ZoomPanControl other, FileEntry entry)
    {
        zoom.ViewChanged += (_, _) =>
        {
            ZoomText.Text = $"{zoom.ZoomPercent:0}%";
            if (_syncing) return;
            _syncing = true;
            try
            {
                var v = zoom.GetView();
                other.SetView(v.Fit, v.Relative, v.Pan);
            }
            finally
            {
                _syncing = false;
            }
        };
        zoom.PointerWheelChanged += (_, e) =>
        {
            zoom.ZoomBy(e.Delta.Y > 0 ? 1.15 : 1 / 1.15, e.GetPosition(zoom));
            e.Handled = true;
        };
        zoom.HigherResolutionNeeded += async (_, _) =>
        {
            var full = await _images.LoadFullAsync(entry);
            if (full is null) return;
            _owned.Add(full);
            zoom.Source = full.Bitmap;
        };
    }

    private async Task Load(ZoomPanControl zoom, TextBlock message, FileEntry entry)
    {
        var image = await _images.GetAsync(entry);
        if (image is null)
        {
            message.Text = "Cannot display this file.";
            return;
        }

        zoom.SourceSize = new Size(image.SourceWidth, image.SourceHeight);
        zoom.Source = image.Bitmap;
    }

    private void OnFit(object? sender, RoutedEventArgs e) => LeftZoom.ZoomToFit();

    private void OnActual(object? sender, RoutedEventArgs e) => LeftZoom.ZoomToActual();
}
