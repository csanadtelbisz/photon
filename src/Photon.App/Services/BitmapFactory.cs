using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Photon.Core.Imaging;

namespace Photon.App.Services;

public static class BitmapFactory
{
    public static WriteableBitmap Create(RawImage raw)
    {
        var bitmap = new WriteableBitmap(new PixelSize(raw.Width, raw.Height), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Unpremul);
        using var fb = bitmap.Lock();
        var rowBytes = raw.Width * 4;
        for (var y = 0; y < raw.Height; y++)
            Marshal.Copy(raw.Rgba, y * rowBytes, fb.Address + y * fb.RowBytes, rowBytes);
        return bitmap;
    }
}
