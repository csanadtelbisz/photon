namespace Photon.App.Services;

/// <summary>Thumbnail slot size from settings (in screen pixels), converted to layout units for the current display scale.</summary>
public static class ThumbnailMetrics
{
    private const double TilePadding = 12;
    private const double GridTextHeight = 38;
    private const double StripTextHeight = 22;

    public static int PixelWidth { get; private set; } = 240;
    public static int PixelHeight { get; private set; } = 180;
    public static double Scaling { get; private set; } = 1;

    public static double ThumbWidth => PixelWidth / Scaling;
    public static double ThumbHeight => PixelHeight / Scaling;
    public static double TileWidth => ThumbWidth + TilePadding;
    public static double TileHeight => ThumbHeight + TilePadding + GridTextHeight;

    /// <summary>Real tile height measured by the layout, 0 until a tile was laid out. Used for paging and scrolling.</summary>
    public static double MeasuredTileHeight { get; set; }

    public static double RowHeight => MeasuredTileHeight > 0 ? MeasuredTileHeight : TileHeight;

    public static double StripThumbWidth => 96;
    public static double StripThumbHeight => 72;
    public static double StripTileWidth => StripThumbWidth + TilePadding;
    public static double StripTileHeight => StripThumbHeight + TilePadding + StripTextHeight;

    public static int DecodeSize => Math.Clamp(Math.Max(PixelWidth, PixelHeight), 96, 1024);

    public static event Action? Changed;

    public static void Update(int width, int height, double scaling)
    {
        width = Math.Clamp(width, 64, 1024);
        height = Math.Clamp(height, 48, 1024);
        scaling = Math.Max(0.5, scaling);
        if (width == PixelWidth && height == PixelHeight && Math.Abs(scaling - Scaling) < 0.001) return;

        MeasuredTileHeight = 0;
        PixelWidth = width;
        PixelHeight = height;
        Scaling = scaling;
        Changed?.Invoke();
    }
}
