namespace Photon.Core.Imaging;

public static class ImageFormats
{
    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".gif", ".bmp", ".tif", ".tiff",
        ".webp", ".heic", ".heif", ".avif", ".pdf",
    };

    private static readonly HashSet<string> Videos = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".mpg", ".mpeg", ".avi", ".mov", ".hevc", ".h265",
    };

    public static bool IsSupported(string extension) => Images.Contains(extension) || Videos.Contains(extension);

    public static bool IsVideo(string extension) => Videos.Contains(extension);

    public static string Label(string extension)
    {
        var e = extension.TrimStart('.').ToUpperInvariant();
        return e switch
        {
            "JPEG" or "JPE" or "JFIF" => "JPG",
            "TIFF" => "TIF",
            _ => e,
        };
    }
}
