using Photon.Core.Imaging;
using Photon.Core.IO;

namespace Photon.App.Services;

/// <summary>
/// Starts decoding the file Photon was launched with before the UI framework is up, so the decode
/// runs in parallel with window setup. The viewer picks the result up through <see cref="Take"/>.
/// </summary>
internal static class LaunchPreload
{
    private const int MaxDimension = 3840;
    private static string? _path;
    private static Task<RawImage?>? _task;

    public static void Start(IEnumerable<string> args)
    {
        var file = args.FirstOrDefault(a => File.Exists(a)
            && ImageFormats.IsSupported(Path.GetExtension(a)) && !ImageFormats.IsVideo(Path.GetExtension(a)));
        if (file is null) return;
        _path = PathKey.Normalize(file);
        _task = Task.Run<RawImage?>(() =>
        {
            try { return ImageDecoder.Decode(file, MaxDimension); }
            catch { return null; }
        });
    }

    public static Task<RawImage?>? Take(string path, int maxDimension)
    {
        if (_task is not { } task || maxDimension > MaxDimension || !PathKey.Comparer.Equals(path, _path)) return null;
        _task = null;
        return task;
    }
}
