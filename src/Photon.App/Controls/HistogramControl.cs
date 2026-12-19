using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Photon.Core.Imaging;

namespace Photon.App.Controls;

public sealed class HistogramControl : Control
{
    public static readonly StyledProperty<Histogram?> HistogramProperty =
        AvaloniaProperty.Register<HistogramControl, Histogram?>(nameof(Histogram));

    static HistogramControl()
    {
        AffectsRender<HistogramControl>(HistogramProperty);
    }

    public Histogram? Histogram
    {
        get => GetValue(HistogramProperty);
        set => SetValue(HistogramProperty, value);
    }

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(40, 128, 128, 128)), null, new Rect(0, 0, w, h), 4, 4);
        if (Histogram is not { } hist || w < 4 || h < 4) return;

        Draw(ctx, hist.Luma, hist.Max, w, h, Color.FromArgb(110, 200, 200, 200));
        Draw(ctx, hist.Red, hist.Max, w, h, Color.FromArgb(120, 255, 64, 64));
        Draw(ctx, hist.Green, hist.Max, w, h, Color.FromArgb(120, 64, 220, 64));
        Draw(ctx, hist.Blue, hist.Max, w, h, Color.FromArgb(120, 72, 120, 255));
    }

    private static void Draw(DrawingContext ctx, int[] bins, int max, double w, double h, Color color)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(new Point(0, h), true);
            for (var i = 0; i < 256; i++)
            {
                var y = h - Math.Min(1.0, bins[i] / (double)max) * (h - 2);
                g.LineTo(new Point(i / 255.0 * w, y));
            }

            g.LineTo(new Point(w, h));
            g.EndFigure(true);
        }

        ctx.DrawGeometry(new SolidColorBrush(color), null, geometry);
    }
}
