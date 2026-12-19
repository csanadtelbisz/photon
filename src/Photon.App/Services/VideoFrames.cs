using Photon.Core.Imaging;

namespace Photon.App.Services;

/// <summary>Reads the first frame of a video. Windows only (Media Foundation through WinRT); returns null elsewhere.</summary>
public static class VideoFrames
{
    public static RawImage? TryGetFirstFrame(string path, int maxDimension)
    {
#if WINDOWS
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763)) return null;
        try
        {
            return Task.Run(() => ReadAsync(path, maxDimension)).GetAwaiter().GetResult();
        }
        catch
        {
            return null;
        }
#else
        return null;
#endif
    }

#if WINDOWS
    private static async Task<RawImage?> ReadAsync(string path, int maxDimension)
    {
        var file = await global::Windows.Storage.StorageFile.GetFileFromPathAsync(path);
        var clip = await global::Windows.Media.Editing.MediaClip.CreateFromFileAsync(file);
        var props = clip.GetVideoEncodingProperties();
        int w = (int)props.Width, h = (int)props.Height;
        if (w <= 0 || h <= 0) return null;

        var scale = maxDimension > 0 ? Math.Min(1.0, maxDimension / (double)Math.Max(w, h)) : 1.0;
        var composition = new global::Windows.Media.Editing.MediaComposition();
        composition.Clips.Add(clip);
        using var stream = await composition.GetThumbnailAsync(
            TimeSpan.Zero,
            Math.Max(1, (int)Math.Round(w * scale)),
            Math.Max(1, (int)Math.Round(h * scale)),
            global::Windows.Media.Editing.VideoFramePrecision.NearestFrame);

        var data = new byte[stream.Size];
        using var reader = new global::Windows.Storage.Streams.DataReader(stream);
        await reader.LoadAsync((uint)stream.Size);
        reader.ReadBytes(data);
        return ImageDecoder.DecodeBuffer(data, 0, w, h);
    }
#endif
}
