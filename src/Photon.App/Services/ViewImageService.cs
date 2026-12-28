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

/// <summary>
/// Keeps decoded photos for the full screen viewer. The most recently used photos stay, the rest are
/// disposed, so memory use is bounded by a photo count and a byte limit.
/// </summary>
public sealed class ViewImageService
{
    private const long MaxBytes = 1536L * 1024 * 1024;

    private readonly Dictionary<string, Task<ViewImage?>> _cache = new(PathKey.Comparer);
    private readonly Dictionary<string, Task<ViewImage?>> _fullCache = new(PathKey.Comparer);
    private readonly Dictionary<string, LinkedListNode<string>> _nodes = new(PathKey.Comparer);
    private readonly LinkedList<string> _recent = new();
    private readonly object _recentLock = new();
    private readonly SemaphoreSlim _decodeGate = new(2);

    public int MaxDimension { get; set; } = 3840;

    public Task<ViewImage?> GetAsync(FileEntry entry)
    {
        Touch(entry.Path);
        if (_fullCache.TryGetValue(entry.Path, out var full)) return full;
        if (!_cache.TryGetValue(entry.Path, out var task))
        {
            var max = MaxDimension;
            var preloaded = LaunchPreload.Take(entry.Path, max);
            task = _cache[entry.Path] = preloaded is null
                ? Task.Run(() => Decode(entry.Path, max, cached: true))
                : preloaded.ContinueWith(t => t.Result is { } raw ? ToImage(raw, cached: true) : Decode(entry.Path, max, cached: true),
                    TaskScheduler.Default);
        }

        return task;
    }

    /// <summary>Decodes the neighbors in full resolution, nearest first, and keeps the <paramref name="keep"/> most recently used photos.</summary>
    public void Prefetch(FileEntry current, IReadOnlyList<FileEntry> neighbors, int keep)
    {
        var photos = neighbors.Where(e => !ImageFormats.IsVideo(e.Extension)).ToList();
        for (var i = photos.Count - 1; i >= 0; i--) Touch(photos[i].Path);
        if (!ImageFormats.IsVideo(current.Extension)) Touch(current.Path);

        foreach (var e in photos) StartFull(e);
        Evict(Math.Max(keep, photos.Count + 1));
    }

    public Task<ViewImage?> PreloadFullAsync(FileEntry entry)
    {
        Touch(entry.Path);
        if (!_fullCache.TryGetValue(entry.Path, out var task))
            task = _fullCache[entry.Path] = Task.Run(() => Decode(entry.Path, 0, cached: true));
        return task;
    }

    public Task<ViewImage?> LoadFullAsync(FileEntry entry) => PreloadFullAsync(entry);

    public void Trim(IReadOnlyCollection<string> keep)
    {
        foreach (var path in _cache.Keys.Concat(_fullCache.Keys).Distinct(PathKey.Comparer).Where(k => !keep.Contains(k, PathKey.Comparer)).ToList())
            Remove(path);
    }

    private void StartFull(FileEntry entry)
    {
        if (_fullCache.ContainsKey(entry.Path)) return;
        var path = entry.Path;
        _fullCache[path] = Task.Run(async () =>
        {
            await _decodeGate.WaitAsync();
            try { return IsWanted(path) ? Decode(path, 0, cached: true) : null; }
            finally { _decodeGate.Release(); }
        });
    }

    private void Touch(string path)
    {
        lock (_recentLock)
        {
            if (_nodes.TryGetValue(path, out var node)) _recent.Remove(node);
            else node = new LinkedListNode<string>(path);
            _recent.AddFirst(node);
            _nodes[path] = node;
        }
    }

    private bool IsWanted(string path)
    {
        lock (_recentLock) return _nodes.ContainsKey(path);
    }

    private void Evict(int keep)
    {
        while (true)
        {
            string? oldest;
            lock (_recentLock)
            {
                if (_recent.Count <= 1) return;
                oldest = _recent.Last!.Value;
                if (_recent.Count <= keep && CachedBytes() <= MaxBytes) return;
            }

            Remove(oldest);
        }
    }

    private long CachedBytes()
    {
        long total = 0;
        foreach (var task in _cache.Values.Concat(_fullCache.Values))
            if (task.IsCompletedSuccessfully && task.Result is { } image)
                total += image.Bitmap.PixelSize.Width * (long)image.Bitmap.PixelSize.Height * 4;
        return total;
    }

    private void Remove(string path)
    {
        lock (_recentLock)
        {
            if (_nodes.Remove(path, out var node)) _recent.Remove(node);
        }

        Release(_cache, path);
        Release(_fullCache, path);
    }

    private static void Release(Dictionary<string, Task<ViewImage?>> cache, string path)
    {
        if (!cache.Remove(path, out var task)) return;
        if (task.IsCompletedSuccessfully) task.Result?.DisposeLater();
        else _ = task.ContinueWith(t => t.Result?.DisposeLater(), TaskContinuationOptions.OnlyOnRanToCompletion);
    }

    public void Clear() => Trim([]);

    private static ViewImage? Decode(string path, int maxDimension, bool cached)
    {
        try
        {
            return ToImage(ImageDecoder.Decode(path, maxDimension), cached);
        }
        catch
        {
            return null;
        }
    }

    private static ViewImage? ToImage(RawImage raw, bool cached)
    {
        try
        {
            var full = Math.Max(raw.Width, raw.Height) >= Math.Max(raw.SourceWidth, raw.SourceHeight) - 1;
            return new ViewImage(BitmapFactory.Create(raw), raw.SourceWidth, raw.SourceHeight, full) { Cached = cached };
        }
        catch
        {
            return null;
        }
    }
}
