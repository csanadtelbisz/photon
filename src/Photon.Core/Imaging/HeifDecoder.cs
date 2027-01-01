using ImageMagick;

namespace Photon.Core.Imaging;

/// <summary>HEIC/HEIF decoding through ImageMagick, which bundles an HEVC decoder that libvips lacks.</summary>
internal static class HeifDecoder
{
    public static (int Width, int Height)? ReadSize(string path)
    {
        try
        {
            using var image = new MagickImage();
            image.Ping(path);
            var swap = (int)image.Orientation is >= 5 and <= 8;
            return swap ? ((int)image.Height, (int)image.Width) : ((int)image.Width, (int)image.Height);
        }
        catch
        {
            return null;
        }
    }

    public static RawImage Decode(string path, int maxDimension)
    {
        using var image = new MagickImage(path);
        image.AutoOrient();
        var sourceW = (int)image.Width;
        var sourceH = (int)image.Height;

        if (maxDimension > 0 && Math.Max(sourceW, sourceH) > maxDimension)
            image.Resize(new MagickGeometry((uint)maxDimension, (uint)maxDimension));

        using var pixels = image.GetPixelsUnsafe();
        var bytes = pixels.ToByteArray(PixelMapping.RGBA)
                    ?? throw new InvalidOperationException("Could not read HEIC pixels.");
        return new RawImage(bytes, (int)image.Width, (int)image.Height, sourceW, sourceH);
    }

    public static void EncodeJpeg(string inputPath, string outputPath, int maxDimension)
    {
        using var image = new MagickImage(inputPath);
        image.AutoOrient();
        var sourceWidth = (int)image.Width;
        var sourceHeight = (int)image.Height;
        var longestEdge = Math.Max(sourceWidth, sourceHeight);
        if (maxDimension > 0 && longestEdge > maxDimension)
        {
            var scale = (double)maxDimension / longestEdge;
            image.Resize(Math.Max(1, (uint)Math.Round(sourceWidth * scale)), Math.Max(1, (uint)Math.Round(sourceHeight * scale)));
        }
        image.Format = MagickFormat.Jpeg;
        image.Quality = 95;
        image.Write(outputPath);
    }
}
