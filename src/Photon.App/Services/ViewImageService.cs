using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Photon.Core.Imaging;
using Photon.Core.IO;

namespace Photon.App.Services;

public sealed class ViewImage
{
    public ViewImage(Bitmap bitmap, int sourceWidth, int sourceHeight, bool isFull, bool owned = true)
    {
        Bitmap = bitmap;
        SourceWidth = sourceWidth;
        SourceHeight = sourceHeight;
        IsFull = isFull;
        Owned = owned;
    }

    public Bitmap Bitmap { get; }
    public int SourceWidth { get; }
    public int SourceHeight { get; }
    public bool IsFull { get; }
    public bool Owned { get; }
    public bool Cached { get; internal set; }

    public void DisposeLater()
    {
        if (Owned) Dispatcher.UIThread.Post(Bitmap.Dispose, DispatcherPriority.Background);
    }
}

public sealed class ViewImageService
{
    private readonly Dictionary<string, Task<ViewImage?>> _cache = new(PathKey.Comparer);

    public int MaxDimension { get; set; } = 3840;

    public Task<ViewImage?> GetAsync(FileEntry entry)
    {
        if (!_cache.TryGetValue(entry.Path, out var task))
        {
            var max = MaxDimension;
            task = _cache[entry.Path] = Task.Run(() => Decode(entry.Path, max, cached: true));
        }

        return task;
    }

    public void Prefetch(IEnumerable<FileEntry> entries)
    {
        foreach (var e in entries)
            if (!ImageFormats.IsVideo(e.Extension)) _ = GetAsync(e);
    }

    public Task<ViewImage?> LoadFullAsync(FileEntry entry) => Task.Run(() => Decode(entry.Path, 0, cached: false));

    public void Trim(IReadOnlyCollection<string> keep)
    {
        foreach (var path in _cache.Keys.Where(k => !keep.Contains(k, PathKey.Comparer)).ToList())
        {
            var task = _cache[path];
            _cache.Remove(path);
            if (task.IsCompletedSuccessfully) task.Result?.DisposeLater();
            else _ = task.ContinueWith(t => t.Result?.DisposeLater(), TaskContinuationOptions.OnlyOnRanToCompletion);
        }
    }

    public void Clear() => Trim([]);

    private static ViewImage? Decode(string path, int maxDimension, bool cached)
    {
        try
        {
            var raw = ImageDecoder.Decode(path, maxDimension);
            var full = Math.Max(raw.Width, raw.Height) >= Math.Max(raw.SourceWidth, raw.SourceHeight) - 1;
            return new ViewImage(BitmapFactory.Create(raw), raw.SourceWidth, raw.SourceHeight, full) { Cached = cached };
        }
        catch
        {
            return null;
        }
    }
}
