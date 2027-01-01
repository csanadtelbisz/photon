using NetVips;

namespace Photon.Core.Imaging;

public static class ImageDecoder
{
    static ImageDecoder()
    {
        Cache.Max = 0;
        Cache.MaxMem = 0;
        Cache.MaxFiles = 0;
    }

    public static (int Width, int Height)? ReadSize(string path)
    {
        if (IsHeif(path) && HeifDecoder.ReadSize(path) is { } size) return size;

        try
        {
            using var img = Image.NewFromFile(path);
            return Oriented(img);
        }
        catch
        {
            return null;
        }
    }

    public static RawImage Decode(string path, int maxDimension)
    {
        if (!IsHeif(path)) return DecodeWithVips(path, maxDimension);

        try
        {
            return HeifDecoder.Decode(path, maxDimension);
        }
        catch
        {
            return DecodeWithVips(path, maxDimension);
        }
    }

    public static void EncodeJpeg(string inputPath, string outputPath, int maxDimension)
    {
        if (!IsHeif(inputPath)) throw new NotSupportedException("Direct JPEG encoding is only used for HEIF images.");
        HeifDecoder.EncodeJpeg(inputPath, outputPath, maxDimension);
    }

    public static RawImage DecodeBuffer(byte[] data, int maxDimension, int sourceWidth, int sourceHeight)
    {
        using var img = maxDimension > 0
            ? Image.ThumbnailBuffer(data, maxDimension, height: maxDimension, size: Enums.Size.Down)
            : Image.NewFromBuffer(data);
        var (pixels, width, height) = ToRgbaPixels(img);
        return new RawImage(pixels, width, height, sourceWidth, sourceHeight);
    }

    private static bool IsHeif(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".heic" or ".heif";

    private static RawImage DecodeWithVips(string path, int maxDimension)
    {
        int sourceW, sourceH;
        using (var header = Image.NewFromFile(path))
            (sourceW, sourceH) = Oriented(header);

        using var source = maxDimension > 0 ? null : Image.NewFromFile(path);
        using var img = maxDimension > 0
            ? Image.Thumbnail(path, maxDimension, maxDimension, Enums.Size.Down)
            : source!.Autorot();

        var (pixels, width, height) = ToRgbaPixels(img);
        return new RawImage(pixels, width, height, sourceW, sourceH);
    }

    /// <summary>Writes the image as RGBA bytes and disposes every intermediate, so no file handle waits for the garbage collector.</summary>
    private static (byte[] Pixels, int Width, int Height) ToRgbaPixels(Image img)
    {
        var current = img;
        var created = new List<Image>();
        try
        {
            if (current.Contains("icc-profile-data") && current.Interpretation != Enums.Interpretation.Cmyk)
            {
                try { current = Track(current.IccTransform("srgb", embedded: true)); }
                catch { current = img; }
            }

            if (current.Interpretation != Enums.Interpretation.Srgb)
                current = Track(current.Colourspace(Enums.Interpretation.Srgb));

            if (current.Format != Enums.BandFormat.Uchar)
                current = Track(current.Cast(Enums.BandFormat.Uchar));

            if (current.Bands == 3)
                current = Track(current.Bandjoin(255));
            else if (current.Bands > 4)
                current = Track(current.ExtractBand(0, 4));

            return (current.WriteToMemory<byte>(), current.Width, current.Height);
        }
        finally
        {
            foreach (var image in created) image.Dispose();
        }

        Image Track(Image next)
        {
            created.Add(next);
            return next;
        }
    }

    private static (int, int) Oriented(Image img)
    {
        var swap = false;
        if (img.Contains("orientation"))
        {
            try { swap = Convert.ToInt32(img.Get("orientation")) is >= 5 and <= 8; }
            catch { }
        }

        return swap ? (img.Height, img.Width) : (img.Width, img.Height);
    }
}

