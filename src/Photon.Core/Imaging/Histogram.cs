namespace Photon.Core.Imaging;

public sealed class Histogram
{
    public int[] Red { get; } = new int[256];
    public int[] Green { get; } = new int[256];
    public int[] Blue { get; } = new int[256];
    public int[] Luma { get; } = new int[256];

    public int Max { get; private set; }

    public static Histogram Compute(RawImage image)
    {
        var h = new Histogram();
        var d = image.Rgba;
        for (var i = 0; i + 3 < d.Length; i += 4)
        {
            if (d[i + 3] == 0) continue;
            int r = d[i], g = d[i + 1], b = d[i + 2];
            h.Red[r]++;
            h.Green[g]++;
            h.Blue[b]++;
            h.Luma[(r * 299 + g * 587 + b * 114) / 1000]++;
        }

        var max = 0;
        for (var i = 1; i < 255; i++)
            max = Math.Max(max, Math.Max(Math.Max(h.Red[i], h.Green[i]), Math.Max(h.Blue[i], h.Luma[i])));
        h.Max = Math.Max(max, 1);
        return h;
    }
}
