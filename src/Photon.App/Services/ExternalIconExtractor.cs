using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Photon.App.Services;

public static class ExternalIconExtractor
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellFileInfo
    {
        public IntPtr Icon;
        public int IconIndex;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        public bool IsIcon;
        public uint HotspotX;
        public uint HotspotY;
        public IntPtr MaskBitmap;
        public IntPtr ColorBitmap;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeBitmap
    {
        public int Type;
        public int Width;
        public int Height;
        public int WidthBytes;
        public ushort Planes;
        public ushort BitsPixel;
        public IntPtr Bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ColorsUsed;
        public uint ColorsImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public BitmapInfoHeader Header;
        public uint Colors;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attributes, out ShellFileInfo info, uint size, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetIconInfo(IntPtr icon, out IconInfo info);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    [DllImport("gdi32.dll", EntryPoint = "GetObjectW", SetLastError = true)]
    private static extern int GetObject(IntPtr handle, int size, out NativeBitmap bitmap);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, byte[] bits, ref BitmapInfo info, uint usage);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr handle);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr handle);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr window, IntPtr dc);

    public static string? ExtractPngBase64(string path)
    {
        if (!OperatingSystem.IsWindows()) return null;
        var iconHandle = IntPtr.Zero;
        IntPtr dc = IntPtr.Zero;
        IntPtr screenDc = IntPtr.Zero;
        IntPtr oldBitmap = IntPtr.Zero;
        IconInfo iconInfo = default;
        try
        {
            var size = (uint)Marshal.SizeOf<ShellFileInfo>();
            _ = SHGetFileInfo(path, 0, out var fileInfo, size, 0x100 | 0);
            iconHandle = fileInfo.Icon;
            if (iconHandle == IntPtr.Zero || !GetIconInfo(iconHandle, out iconInfo) || iconInfo.ColorBitmap == IntPtr.Zero) return null;
            if (GetObject(iconInfo.ColorBitmap, Marshal.SizeOf<NativeBitmap>(), out var bitmap) == 0) return null;
            var width = bitmap.Width;
            var height = bitmap.Height;
            if (width <= 0 || height <= 0) return null;
            var bits = new byte[width * height * 4];
            screenDc = GetDC(IntPtr.Zero);
            dc = CreateCompatibleDC(screenDc);
            oldBitmap = SelectObject(dc, iconInfo.ColorBitmap);
            var info = new BitmapInfo
            {
                Header = new BitmapInfoHeader
                {
                    Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
                    Width = width,
                    Height = -height,
                    Planes = 1,
                    BitCount = 32,
                    Compression = 0,
                    SizeImage = (uint)bits.Length,
                },
            };
            if (GetDIBits(dc, iconInfo.ColorBitmap, 0, (uint)height, bits, ref info, 0) == 0) return null;
            using var image = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
            using (var framebuffer = image.Lock()) Marshal.Copy(bits, 0, framebuffer.Address, bits.Length);
            using var stream = new MemoryStream();
            image.Save(stream, PngBitmapEncoderOptions.Default);
            return Convert.ToBase64String(stream.ToArray());
        }
        catch { return null; }
        finally
        {
            if (oldBitmap != IntPtr.Zero && dc != IntPtr.Zero) SelectObject(dc, oldBitmap);
            if (dc != IntPtr.Zero) DeleteDC(dc);
            if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
            if (iconInfo.MaskBitmap != IntPtr.Zero) DeleteObject(iconInfo.MaskBitmap);
            if (iconInfo.ColorBitmap != IntPtr.Zero) DeleteObject(iconInfo.ColorBitmap);
            if (iconHandle != IntPtr.Zero) DestroyIcon(iconHandle);
        }
    }
}
