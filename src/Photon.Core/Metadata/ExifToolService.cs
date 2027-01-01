using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Photon.Core.Metadata;

public sealed class ExifToolService : IDisposable
{
    private const string ReadyMarker = "{ready}";
    private static readonly string[] LowPriorityGroups = ["System", "File", "ExifTool"];

    private readonly string _exePath;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Process? _process;
    private bool _disposed;

    public ExifToolService(string exePath) => _exePath = exePath;

    public async Task<IReadOnlyList<ExifTag>> ReadAllAsync(string file, CancellationToken ct = default)
    {
        var json = await ExecuteAsync(["-j", "-G1", "-a", "-u", "-charset", "filename=utf8", file], ct);
        var tags = new List<ExifTag>();
        using var doc = JsonDocument.Parse(json);
        foreach (var obj in doc.RootElement.EnumerateArray())
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (prop.Name == "SourceFile") continue;
                var sep = prop.Name.IndexOf(':');
                var group = sep > 0 ? prop.Name[..sep] : "Other";
                var name = sep > 0 ? prop.Name[(sep + 1)..] : prop.Name;
                tags.Add(new ExifTag(group, name, FormatValue(prop.Value)));
            }
        }

        return tags
            .Select((t, i) => (t, i))
            .OrderBy(x => Array.IndexOf(LowPriorityGroups, x.t.Group) is var p && p >= 0 ? p + 1 : 0)
            .ThenBy(x => x.i)
            .Select(x => x.t)
            .ToList();
    }

    public async Task<Dictionary<string, (double Latitude, double Longitude)>> ReadGpsPositionsAsync(
        IReadOnlyList<string> files, CancellationToken ct = default)
    {
        var result = new Dictionary<string, (double Latitude, double Longitude)>(IO.PathKey.Comparer);
        if (files.Count == 0) return result;
        var args = new List<string>
        {
            "-j", "-G1", "-a", "-fast", "-GPSPosition", "-GPSLatitude", "-GPSLongitude",
            "-GPSLatitudeRef", "-GPSLongitudeRef", "-charset", "filename=utf8",
        };
        args.AddRange(files);
        using var doc = JsonDocument.Parse(await ExecuteAsync(args, ct));
        foreach (var obj in doc.RootElement.EnumerateArray())
        {
            if (!obj.TryGetProperty("SourceFile", out var src)) continue;
            var tags = obj.EnumerateObject().Where(p => p.Name != "SourceFile").Select(p =>
            {
                var separator = p.Name.IndexOf(':');
                return new ExifTag(separator < 0 ? "Other" : p.Name[..separator],
                    separator < 0 ? p.Name : p.Name[(separator + 1)..], FormatValue(p.Value));
            }).ToList();
            if (MetadataValueFormatter.TryGetPosition(tags, out var latitude, out var longitude))
                result[IO.PathKey.Normalize(src.GetString() ?? "")] = (latitude, longitude);
        }

        return result;
    }

    public async Task CopyMetadataAsync(string source, string destination, CancellationToken ct = default)
    {
        var output = await ExecuteAsync(
            ["-charset", "filename=utf8", "-TagsFromFile", source, "-all:all", "-overwrite_original", destination],
            ct);
        if (!output.Contains("1 image files updated", StringComparison.OrdinalIgnoreCase))
            throw new IOException($"ExifTool could not copy metadata to {Path.GetFileName(destination)}.");
    }

    public async Task<Dictionary<string, TimeInfo>> ReadTimeInfoAsync(IReadOnlyList<string> files, CancellationToken ct = default)
    {
        var result = new Dictionary<string, TimeInfo>(IO.PathKey.Comparer);
        if (files.Count == 0) return result;

        var args = new List<string>
        {
            "-j", "-G1", "-a", "-fast", "-DateTimeOriginal", "-CreateDate", "-ModifyDate", "-CreationDate",
            "-OffsetTime", "-OffsetTimeOriginal", "-OffsetTimeDigitized", "-charset", "filename=utf8",
        };
        args.AddRange(files);

        using var doc = JsonDocument.Parse(await ExecuteAsync(args, ct));
        foreach (var obj in doc.RootElement.EnumerateArray())
        {
            if (!obj.TryGetProperty("SourceFile", out var src)) continue;
            var tags = obj.EnumerateObject()
                .Where(p => p.Name != "SourceFile")
                .GroupBy(p => p.Name)
                .ToDictionary(g => g.Key, g => FormatValue(g.First().Value));
            result[IO.PathKey.Normalize(src.GetString() ?? "")] = ExifTime.ReadInfo(tags);
        }

        return result;
    }

    public async Task WriteOffsetAsync(string file, TimeSpan offset, TimeInfo info, bool isVideo, CancellationToken ct = default)
    {
        var tags = ExifTime.BuildWriteArgs(info, offset, isVideo);
        if (tags.Count == 0) throw new IOException("The file has no date to attach a time zone to.");

        var args = new List<string> { "-charset", "filename=utf8", "-overwrite_original", "-P", "-m" };
        args.AddRange(tags);
        args.Add(file);
        var output = await ExecuteAsync(args, ct);
        if (!output.Contains("1 image files updated", StringComparison.OrdinalIgnoreCase))
            throw new IOException($"ExifTool could not write the time zone to {Path.GetFileName(file)}.");
    }

    public async Task WriteMetadataChangesAsync(string file, IReadOnlyList<MetadataTagChange> changes, CancellationToken ct = default)
    {
        if (changes.Count == 0) return;
        var args = new List<string> { "-charset", "filename=utf8", "-overwrite_original", "-P", "-m" };
        args.AddRange(changes.Select(c => $"-{c.Group}:{c.Name}={c.NewValue}"));
        args.Add(file);
        var output = await ExecuteAsync(args, ct);
        if (!output.Contains("1 image files updated", StringComparison.OrdinalIgnoreCase))
            throw new IOException($"ExifTool could not update metadata for {Path.GetFileName(file)}.");
    }

    public async Task CopyMetadataFromAsync(string source, string destination, CancellationToken ct = default)
    {
        var sourcePath = Path.GetFullPath(source);
        var destinationPath = Path.GetFullPath(destination);
        if (!File.Exists(sourcePath)) throw new FileNotFoundException("The source file no longer exists.", sourcePath);
        var output = await ExecuteAsync(["-TagsFromFile", sourcePath, "-all:all", "-overwrite_original", destinationPath], ct);
        if (!output.Contains("1 image files updated", StringComparison.OrdinalIgnoreCase))
            throw new IOException($"ExifTool could not copy metadata from {Path.GetFileName(sourcePath)} to {Path.GetFileName(destinationPath)}. {output.Trim()}");
    }

    /// <summary>The capture time of every file in UTC, picked in the same tag order as <see cref="FastDateReader"/>.</summary>
    public async Task<Dictionary<string, DateTime>> ReadSortDatesAsync(IReadOnlyList<string> files, CancellationToken ct = default)
    {
        var result = new Dictionary<string, DateTime>(IO.PathKey.Comparer);
        if (files.Count == 0) return result;

        var args = new List<string>
        {
            "-j", "-G1", "-a", "-fast", "-DateTimeOriginal", "-OffsetTimeOriginal", "-CreationDate", "-CreateDate",
            "-OffsetTimeDigitized", "-DateTimeCreated", "-SubSecDateTimeOriginal", "-charset", "filename=utf8",
        };
        args.AddRange(files);

        using var doc = JsonDocument.Parse(await ExecuteAsync(args, ct));
        foreach (var obj in doc.RootElement.EnumerateArray())
        {
            if (!obj.TryGetProperty("SourceFile", out var src)) continue;
            var tags = obj.EnumerateObject()
                .Where(p => p.Name != "SourceFile")
                .GroupBy(p => p.Name)
                .ToDictionary(g => g.Key, g => FormatValue(g.First().Value));
            if (ExifTime.PickSortDate(ExifTime.BuildSortTags(tags)) is { } date)
                result[IO.PathKey.Normalize(src.GetString() ?? "")] = date;
        }

        return result;
    }

    private static string? Str(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string FormatValue(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => (v.GetString() ?? "").Replace(" deg ", "° "),
        JsonValueKind.Array => string.Join(", ", v.EnumerateArray().Select(FormatValue)),
        JsonValueKind.Object => v.GetRawText(),
        _ => v.ToString(),
    };

    private async Task<string> ExecuteAsync(IReadOnlyList<string> args, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var process = EnsureStarted();
            var input = process.StandardInput;
            foreach (var a in args)
                await input.WriteLineAsync(a);
            await input.WriteLineAsync("-execute");
            await input.FlushAsync(ct);

            var sb = new StringBuilder();
            while (true)
            {
                var line = await process.StandardOutput.ReadLineAsync(ct);
                if (line is null)
                {
                    ResetProcess();
                    throw new IOException("exiftool exited unexpectedly.");
                }

                if (line == ReadyMarker) break;
                sb.AppendLine(line);
            }

            var text = sb.ToString();
            return string.IsNullOrWhiteSpace(text) ? "[]" : text;
        }
        catch (OperationCanceledException)
        {
            ResetProcess();
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    private Process EnsureStarted()
    {
        if (_process is { HasExited: false }) return _process;

        var psi = new ProcessStartInfo(_exePath)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        foreach (var a in new[] { "-stay_open", "True", "-charset", "utf8", "-@", "-" })
            psi.ArgumentList.Add(a);

        var p = Process.Start(psi) ?? throw new IOException("Could not start exiftool.");
        p.ErrorDataReceived += static (_, _) => { };
        p.BeginErrorReadLine();
        _process = p;
        return p;
    }

    private void ResetProcess()
    {
        try { _process?.Kill(true); } catch { }
        _process?.Dispose();
        _process = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            if (_process is { HasExited: false })
            {
                _process.StandardInput.WriteLine("-stay_open");
                _process.StandardInput.WriteLine("False");
                _process.StandardInput.WriteLine("-execute");
                _process.StandardInput.Flush();
                if (!_process.WaitForExit(1000)) _process.Kill(true);
            }
        }
        catch
        {
        }

        _process?.Dispose();
    }
}
