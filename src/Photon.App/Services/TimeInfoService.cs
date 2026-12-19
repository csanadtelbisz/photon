using System.Collections.Concurrent;
using Photon.Core.IO;
using Photon.Core.Metadata;

namespace Photon.App.Services;

/// <summary>Reads and remembers the capture time stored in each file's metadata.</summary>
public sealed class TimeInfoService(ExifToolHolder exif)
{
    private readonly ConcurrentDictionary<string, Task<TimeInfo>> _cache = new(PathKey.Comparer);

    public Task<TimeInfo> GetAsync(FileEntry entry)
    {
        if (exif.Service is not { } service) return Task.FromResult(TimeInfo.Empty);
        return _cache.GetOrAdd(entry.Path, async path =>
        {
            try
            {
                var all = await service.ReadTimeInfoAsync([path]);
                return all.Values.FirstOrDefault() ?? TimeInfo.Empty;
            }
            catch
            {
                _cache.TryRemove(path, out _);
                return TimeInfo.Empty;
            }
        });
    }

    public void Set(string path, TimeInfo info) => _cache[path] = Task.FromResult(info);

    public void Invalidate(string path) => _cache.TryRemove(path, out _);
}
