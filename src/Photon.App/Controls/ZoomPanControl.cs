using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Rendering;

namespace Photon.App.Controls;

public sealed class ZoomPanControl : Control
{
    private const double MinZoom = 0.02;
    private const double MaxZoom = 32;

    public static readonly StyledProperty<Bitmap?> SourceProperty =
        AvaloniaProperty.Register<ZoomPanControl, Bitmap?>(nameof(Source));

    public static readonly StyledProperty<Size> SourceSizeProperty =
        AvaloniaProperty.Register<ZoomPanControl, Size>(nameof(SourceSize));

    private bool _fit = true;
    private double _zoom = 1;
    private Point _pan;
    private bool _dragging;
    private Point _lastPointer;
    private bool _resolutionRequested;

    static ZoomPanControl()
    {
        AffectsRender<ZoomPanControl>(SourceProperty, SourceSizeProperty);
        FocusableProperty.OverrideDefaultValue<ZoomPanControl>(true);
    }

    public Bitmap? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public Size SourceSize
    {
        get => GetValue(SourceSizeProperty);
        set => SetValue(SourceSizeProperty, value);
    }

    public double ZoomPercent => EffectiveZoom() * 100;

    public event EventHandler? ViewChanged;
    public event EventHandler? HigherResolutionNeeded;

    private double Scaling => TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;

    private double FitZoom()
    {
        var s = SourceSize;
        if (s.Width <= 0 || s.Height <= 0 || Bounds.Width <= 0 || Bounds.Height <= 0) return 1;
        return Math.Min(1, Math.Min(Bounds.Width * Scaling / s.Width, Bounds.Height * Scaling / s.Height));
    }

    private double EffectiveZoom() => _fit ? FitZoom() : _zoom;

    public void ZoomBy(double factor, Point? anchor = null) => SetZoom(EffectiveZoom() * factor, anchor);

    // Zoom is relative to the fit zoom so two images of different resolution stay aligned.
    public (bool Fit, double Relative, Point Pan) GetView() => (_fit, EffectiveZoom() / FitZoom(), _pan);

    public void SetView(bool fit, double relative, Point pan)
    {
        if (fit)
        {
            ZoomToFit();
            return;
        }

        _fit = false;
        _zoom = Math.Clamp(relative * FitZoom(), MinZoom, MaxZoom);
        _pan = pan;
        Changed();
    }

    public void ZoomToFit()
    {
        _fit = true;
        _pan = default;
        Changed();
    }

    public void ZoomToActual(Point? anchor = null) => SetZoom(1, anchor);

    public void ToggleFitActual(Point anchor)
    {
        if (_fit && FitZoom() < 1) ZoomToActual(anchor);
        else ZoomToFit();
    }

    private void SetZoom(double zoom, Point? anchor)
    {
        var old = EffectiveZoom();
        zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        var p = anchor ?? new Point(Bounds.Width / 2, Bounds.Height / 2);
        var center = new Point(Bounds.Width / 2 + _pan.X, Bounds.Height / 2 + _pan.Y);
        var k = zoom / old;
        var newCenter = new Point(p.X - (p.X - center.X) * k, p.Y - (p.Y - center.Y) * k);
        _fit = false;
        _zoom = zoom;
        _pan = new Point(newCenter.X - Bounds.Width / 2, newCenter.Y - Bounds.Height / 2);
        Changed();
    }

    private void Changed()
    {
        ClampPan();
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
        CheckResolution();
    }

    private void CheckResolution()
    {
        if (_resolutionRequested || Source is not { } bmp || SourceSize.Width <= 0) return;
        var needed = SourceSize.Width * EffectiveZoom();
        if (bmp.PixelSize.Width < SourceSize.Width * 0.99 && needed > bmp.PixelSize.Width * 1.02)
        {
            _resolutionRequested = true;
            HigherResolutionNeeded?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ClampPan()
    {
        var z = EffectiveZoom() / Scaling;
        var w = SourceSize.Width * z;
        var h = SourceSize.Height * z;
        var mx = Math.Max(0, (w - Bounds.Width) / 2);
        var my = Math.Max(0, (h - Bounds.Height) / 2);
        _pan = new Point(Math.Clamp(_pan.X, -mx, mx), Math.Clamp(_pan.Y, -my, my));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SourceProperty)
        {
            _resolutionRequested = false;
            CheckResolution();
        }
        else if (change.Property == SourceSizeProperty)
        {
            ClampPan();
            ViewChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void ResetView()
    {
        _fit = true;
        _pan = default;
        _resolutionRequested = false;
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var result = base.ArrangeOverride(finalSize);
        ClampPan();
        ViewChanged?.Invoke(this, EventArgs.Empty);
        return result;
    }

    public override void Render(DrawingContext context)
    {
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        if (Source is not { } bmp || SourceSize.Width <= 0) return;

        var z = EffectiveZoom();
        var dip = z / Scaling;
        var w = SourceSize.Width * dip;
        var h = SourceSize.Height * dip;
        var center = new Point(Bounds.Width / 2 + _pan.X, Bounds.Height / 2 + _pan.Y);
        var dest = new Rect(center.X - w / 2, center.Y - h / 2, w, h);

        var ratio = bmp.PixelSize.Width / SourceSize.Width;
        var drawnScale = z / ratio;
        var options = new RenderOptions
        {
            BitmapInterpolationMode = drawnScale > 2 ? BitmapInterpolationMode.None : BitmapInterpolationMode.HighQuality,
        };
        using (context.PushRenderOptions(options))
        using (context.PushClip(new Rect(Bounds.Size)))
            context.DrawImage(bmp, new Rect(0, 0, bmp.PixelSize.Width, bmp.PixelSize.Height), dest);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.ClickCount == 2)
        {
            ToggleFitActual(e.GetPosition(this));
            return;
        }

        _dragging = true;
        _lastPointer = e.GetPosition(this);
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging) return;
        var p = e.GetPosition(this);
        _pan = new Point(_pan.X + p.X - _lastPointer.X, _pan.Y + p.Y - _lastPointer.Y);
        _lastPointer = p;
        ClampPan();
        InvalidateVisual();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_dragging) return;
        _dragging = false;
        e.Pointer.Capture(null);
    }

    public bool IsDragging => _dragging;
}
