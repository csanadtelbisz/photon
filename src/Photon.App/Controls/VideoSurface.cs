using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Photon.App.Services;
using Photon.App.ViewModels;

namespace Photon.App.Controls;

/// <summary>Draws the current frame of a video player, scaled to fit. A click toggles play and pause.</summary>
public sealed class VideoSurface : Control
{
    public static readonly StyledProperty<VideoPlayerViewModel?> VideoProperty =
        AvaloniaProperty.Register<VideoSurface, VideoPlayerViewModel?>(nameof(Video));

    private VideoEngine? _engine;

    static VideoSurface()
    {
        AffectsRender<VideoSurface>(VideoProperty);
        FocusableProperty.OverrideDefaultValue<VideoSurface>(true);
    }

    public VideoPlayerViewModel? Video
    {
        get => GetValue(VideoProperty);
        set => SetValue(VideoProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != VideoProperty) return;
        if (_engine is not null) _engine.FrameReady -= OnFrame;
        _engine = Video?.Engine;
        if (_engine is not null) _engine.FrameReady += OnFrame;
        InvalidateVisual();
    }

    private void OnFrame() => InvalidateVisual();

    public override void Render(DrawingContext context)
    {
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        if (_engine?.Frame is not { } frame || Bounds.Width <= 0 || Bounds.Height <= 0) return;

        var size = frame.Size;
        var scale = Math.Min(Bounds.Width / size.Width, Bounds.Height / size.Height);
        var w = size.Width * scale;
        var h = size.Height * scale;
        var dest = new Rect((Bounds.Width - w) / 2, (Bounds.Height - h) / 2, w, h);
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
            context.DrawImage(frame, new Rect(size), dest);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.ClickCount == 1) Video?.TogglePlay();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_engine is not null) _engine.FrameReady -= OnFrame;
        _engine = null;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_engine is null && Video is { } v)
        {
            _engine = v.Engine;
            _engine.FrameReady += OnFrame;
        }
    }
}
