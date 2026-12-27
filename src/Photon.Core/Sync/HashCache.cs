using System.Collections.Concurrent;
using System.Security.Cryptography;
using Photon.Core.IO;
using Photon.Core.Imaging;

namespace Photon.Core.Sync;

// Caches the expensive per-file hashes for the lifetime of one dialog session.
// Keys fold in size and last-write time so a re-copied file is re-hashed.
public sealed class HashCache
{
    private readonly ConcurrentDictionary<string, byte[]> _content = new();
    private readonly ConcurrentDictionary<string, byte[]?> _pixels = new();

    public byte[] ContentHash(FileEntry file)
    {
        var key = Key(file);
        if (_content.TryGetValue(key, out var cached)) return cached;
        var hash = ComputeContentHash(file.Path);
        _content[key] = hash;
        return hash;
    }

    // Full-resolution decoded-pixel hash, or null when the image cannot be decoded.
    public byte[]? PixelHashOrNull(FileEntry file)
    {
        var key = Key(file);
        if (_pixels.TryGetValue(key, out var cached)) return cached;
        byte[]? hash;
        try { hash = PixelHash.FullResolution(file.Path); }
        catch { hash = null; }
        _pixels[key] = hash;
        return hash;
    }

    private static string Key(FileEntry file) => $"{PathKey.Normalize(file.Path)}|{file.Length}|{file.Modified.Ticks}";

    private static byte[] ComputeContentHash(string path)
    {
        using var sha = SHA256.Create();
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return sha.ComputeHash(stream);
    }
}
