using Avalonia.Media.Imaging;
using Photon.Core.Imaging;
using Photon.Core.IO;

namespace Photon.App.Services;

public sealed class ThumbnailLease
{
    internal ThumbnailLease(ThumbnailService.CacheEntry entry) => Entry = entry;

    internal ThumbnailService.CacheEntry Entry { get; }
    public Bitmap? Bitmap => Entry.Bitmap;
    public int? Width => Entry.Width;
    public int? Height => Entry.Height;
}

/// <summary>Decodes and caches thumbnails. Visible requests take priority over background preloading.</summary>
public sealed class ThumbnailService
{
    private readonly object _lock = new();
    private readonly Dictionary<string, CacheEntry> _entries = new();
    private readonly LinkedList<CacheEntry> _lru = new();
    private readonly PriorityGate _gate = new(Math.Max(2, Environment.ProcessorCount - 1));
    private long _bytes;

    internal sealed class CacheEntry
    {
        public required string Key { get; init; }
        public Bitmap? Bitmap { get; init; }
        public int? Width { get; init; }
        public int? Height { get; init; }
        public long Bytes { get; init; }
        public int Refs;
        public LinkedListNode<CacheEntry>? Node;
    }

    public int DecodeSize { get; set; } = 256;
    public long CapacityBytes { get; set; } = 512L * 1024 * 1024;

    public async Task<ThumbnailLease> AcquireAsync(FileEntry file, CancellationToken ct)
    {
        var entry = await EnsureAsync(file, high: true, takeRef: true, ct);
        return new ThumbnailLease(entry!);
    }

    public Task PreloadAsync(FileEntry file, CancellationToken ct) => EnsureAsync(file, high: false, takeRef: false, ct);

    public void Release(ThumbnailLease lease)
    {
        lock (_lock)
        {
            lease.Entry.Refs--;
            Trim();
        }
    }

    private async Task<CacheEntry?> EnsureAsync(FileEntry file, bool high, bool takeRef, CancellationToken ct)
    {
        var size = DecodeSize;
        var key = $"{file.Path}|{file.Modified.Ticks}|{file.Length}|{size}";
        if (TryGet(key, takeRef) is { } hit) return hit;
        if (!takeRef && IsFull()) return null;

        await _gate.WaitAsync(high, ct);
        try
        {
            ct.ThrowIfCancellationRequested();
            if (TryGet(key, takeRef) is { } again) return again;
            if (!takeRef && IsFull()) return null;

            var entry = await Task.Run(() => Decode(file, key, size), ct);
            return Insert(entry, takeRef);
        }
        finally
        {
            _gate.Release();
        }
    }

    private bool IsFull()
    {
        lock (_lock) return _bytes > CapacityBytes * 0.95;
    }

    private CacheEntry? TryGet(string key, bool takeRef)
    {
        lock (_lock)
        {
            if (!_entries.TryGetValue(key, out var e)) return null;
            if (takeRef) e.Refs++;
            _lru.Remove(e.Node!);
            _lru.AddFirst(e.Node!);
            return e;
        }
    }

    private CacheEntry Insert(CacheEntry entry, bool takeRef)
    {
        lock (_lock)
        {
            if (_entries.TryGetValue(entry.Key, out var existing))
            {
                entry.Bitmap?.Dispose();
                if (takeRef) existing.Refs++;
                return existing;
            }

            entry.Refs = takeRef ? 1 : 0;
            entry.Node = _lru.AddFirst(entry);
            _entries[entry.Key] = entry;
            _bytes += entry.Bytes;
            Trim();
            return entry;
        }
    }

    private void Trim()
    {
        var node = _lru.Last;
        while (_bytes > CapacityBytes && node is not null)
        {
            var prev = node.Previous;
            var e = node.Value;
            if (e.Refs <= 0)
            {
                _lru.Remove(node);
                _entries.Remove(e.Key);
                _bytes -= e.Bytes;
                e.Bitmap?.Dispose();
            }

            node = prev;
        }
    }

    private static CacheEntry Decode(FileEntry file, string key, int size)
    {
        try
        {
            var raw = ImageFormats.IsVideo(file.Extension)
                ? VideoFrames.TryGetFirstFrame(file.Path, size)
                : ImageDecoder.Decode(file.Path, size);
            if (raw is null) return new CacheEntry { Key = key };

            return new CacheEntry
            {
                Key = key,
                Bitmap = BitmapFactory.Create(raw),
                Width = raw.SourceWidth,
                Height = raw.SourceHeight,
                Bytes = raw.Rgba.LongLength,
            };
        }
        catch
        {
            var s = ImageFormats.IsVideo(file.Extension) ? null : ImageDecoder.ReadSize(file.Path);
            return new CacheEntry { Key = key, Width = s?.Width, Height = s?.Height };
        }
    }
}
