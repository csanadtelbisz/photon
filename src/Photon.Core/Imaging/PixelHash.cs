using System.Security.Cryptography;
using NetVips;

namespace Photon.Core.Imaging;

// Decoded-pixel hashing and downscaled comparison used by folder synchronization.
// Pixels are read at full resolution with orientation applied (via ImageDecoder) so
// two files that differ only in metadata/encoding still compare as equal images.
public static class PixelHash
{
    public static byte[] FullResolution(string path)
    {
        var raw = ImageDecoder.Decode(path, 0);
        var header = new byte[12];
        BitConverter.TryWriteBytes(header.AsSpan(0, 4), raw.Width);
        BitConverter.TryWriteBytes(header.AsSpan(4, 4), raw.Height);
        BitConverter.TryWriteBytes(header.AsSpan(8, 4), raw.Rgba.Length);

        using var sha = SHA256.Create();
        sha.TransformBlock(header, 0, header.Length, null, 0);
        sha.TransformFinalBlock(raw.Rgba, 0, raw.Rgba.Length);
        return sha.Hash!;
    }

    // Mean absolute per-channel difference of two images decoded to the same small size.
    // Returns double.MaxValue when either side cannot be decoded or dimensions disagree.
    public static double MeanChannelDifference(string a, string b, int size)
    {
        RawImage ra, rb;
        try
        {
            ra = ImageDecoder.Decode(a, size);
            rb = ImageDecoder.Decode(b, size);
        }
        catch
        {
            return double.MaxValue;
        }

        if (ra.Width != rb.Width || ra.Height != rb.Height || ra.Rgba.Length != rb.Rgba.Length)
            return double.MaxValue;

        long total = 0;
        for (var i = 0; i < ra.Rgba.Length; i++)
            total += Math.Abs(ra.Rgba[i] - rb.Rgba[i]);
        return (double)total / ra.Rgba.Length;
    }
}
