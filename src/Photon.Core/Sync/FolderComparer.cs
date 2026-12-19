using Photon.Core.Imaging;
using Photon.Core.IO;

namespace Photon.Core.Sync;

// Pure, testable folder comparison for the synchronization dialog.
// Matches supported files by relative path and classifies each pair; the
// expensive hashing is lazy, parallel and cancellable, cached per session.
public sealed class FolderComparer
{
    public const int DownscaleSize = 64;
    public const double CompressionThreshold = 3.0;

    private readonly HashCache _cache;
    private readonly int _parallelism;

    public FolderComparer(HashCache? cache = null, int? parallelism = null)
    {
        _cache = cache ?? new HashCache();
        _parallelism = parallelism ?? Math.Max(2, Environment.ProcessorCount - 1);
    }

    public IReadOnlyList<SyncPair> Compare(string leftRoot, string rightRoot, bool recurse, CancellationToken ct = default) =>
        Compare(leftRoot, rightRoot, recurse, null, ct);

    // onResult(pair, done, total) runs on worker threads, once per classified pair, as soon as it is ready.
    public IReadOnlyList<SyncPair> Compare(string leftRoot, string rightRoot, bool recurse,
        Action<SyncPair, int, int>? onResult, CancellationToken ct = default)
    {
        var left = Enumerate(leftRoot, recurse, ct);
        var right = Enumerate(rightRoot, recurse, ct);

        var keys = new HashSet<string>(left.Keys, PathKey.Comparer);
        keys.UnionWith(right.Keys);

        var pending = new List<(string rel, FileEntry? l, FileEntry? r)>();
        foreach (var key in keys)
        {
            var hasL = left.TryGetValue(key, out var l);
            var hasR = right.TryGetValue(key, out var r);
            pending.Add((hasL ? l.Rel : r.Rel, hasL ? l.Entry : null, hasR ? r.Entry : null));
        }

        var results = new SyncPair[pending.Count];
        var done = 0;
        Parallel.For(0, pending.Count,
            new ParallelOptions { MaxDegreeOfParallelism = _parallelism, CancellationToken = ct },
            i =>
            {
                var (rel, l, r) = pending[i];
                var pair = results[i] = new SyncPair(rel, l, r, Classify(l, r, ct));
                onResult?.Invoke(pair, Interlocked.Increment(ref done), pending.Count);
            });

        return results
            .OrderBy(p => p.RelativePath, PathKey.Comparer)
            .ToList();
    }

    // Classifies a single pair; used on first compare and when re-checking a row after a copy.
    public SyncCategory Classify(FileEntry? left, FileEntry? right, CancellationToken ct = default)
    {
        if (left is null) return SyncCategory.OnlyRight;
        if (right is null) return SyncCategory.OnlyLeft;

        ct.ThrowIfCancellationRequested();
        if (left.Length == right.Length && _cache.ContentHash(left).AsSpan().SequenceEqual(_cache.ContentHash(right)))
            return SyncCategory.Equal;

        if (ImageFormats.IsVideo(left.Extension) || ImageFormats.IsVideo(right.Extension))
            return SyncCategory.Different;

        ct.ThrowIfCancellationRequested();
        var pl = _cache.PixelHashOrNull(left);
        var pr = _cache.PixelHashOrNull(right);
        if (pl is null || pr is null) return SyncCategory.Different;
        if (pl.AsSpan().SequenceEqual(pr)) return SyncCategory.SameImageDifferentMetadata;

        ct.ThrowIfCancellationRequested();
        var ds = PixelHash.MeanChannelDifference(left.Path, right.Path, DownscaleSize);
        return ds < CompressionThreshold ? SyncCategory.SameImageDifferentCompression : SyncCategory.Different;
    }

    private static Dictionary<string, (string Rel, FileEntry Entry)> Enumerate(string root, bool recurse, CancellationToken ct)
    {
        var map = new Dictionary<string, (string, FileEntry)>(PathKey.Comparer);
        if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return map;

        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = recurse,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System,
        };

        foreach (var f in new DirectoryInfo(root).EnumerateFiles("*", options))
        {
            ct.ThrowIfCancellationRequested();
            if (!ImageFormats.IsSupported(f.Extension)) continue;
            var rel = Path.GetRelativePath(root, f.FullName);
            map[rel] = (rel, new FileEntry(f.FullName, f.Name, f.Extension, f.Length, f.CreationTime, f.LastWriteTime));
        }

        return map;
    }
}
