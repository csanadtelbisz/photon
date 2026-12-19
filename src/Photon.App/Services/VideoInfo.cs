using System.Collections.Concurrent;

namespace Photon.App.Services;

public static class VideoInfo
{
    private static readonly ConcurrentDictionary<string, Task<TimeSpan?>> Durations = new(StringComparer.OrdinalIgnoreCase);

    public static Task<TimeSpan?> GetDurationAsync(string path) => Durations.GetOrAdd(path, ReadDurationAsync);

    public static string FormatTime(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    private static async Task<TimeSpan?> ReadDurationAsync(string path)
    {
#if WINDOWS
        try
        {
            var file = await global::Windows.Storage.StorageFile.GetFileFromPathAsync(path);
            var props = await file.Properties.GetVideoPropertiesAsync();
            return props.Duration > TimeSpan.Zero ? props.Duration : null;
        }
        catch
        {
            return null;
        }
#else
        await Task.CompletedTask;
        return null;
#endif
    }
}
