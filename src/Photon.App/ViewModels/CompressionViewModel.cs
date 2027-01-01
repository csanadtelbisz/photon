using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Photon.App.Services;
using Photon.Core.Imaging;
using Photon.Core.IO;

namespace Photon.App.ViewModels;

public sealed partial class CompressionRowViewModel : ViewModelBase
{
    [ObservableProperty] private string _status = "Waiting";
    [ObservableProperty] private string _error = "";
    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _remaining = "";
    [ObservableProperty] private ThumbnailItemViewModel? _outputThumb;
    [ObservableProperty] private bool _useCompressed;
    [ObservableProperty] private bool _isOutdated;

    public CompressionRowViewModel(FileEntry entry, ThumbnailItemViewModel thumb)
    {
        Entry = entry;
        SourceThumb = thumb;
    }

    public FileEntry Entry { get; }
    public ThumbnailItemViewModel SourceThumb { get; }
    public string Name => Entry.Name;
    public bool IsVideo => ImageFormats.IsVideo(Entry.Extension);
    public string OutputPath { get; set; } = "";
    public string? AppliedProfileKey { get; set; }
    public bool HasOutput => OutputThumb is not null;
    public string OriginalSizeText => $"Original: {Entry.Length / (1024d * 1024):N2} MB";
    public string OutputSizeText => OutputThumb is null ? "Compressed: —" : $"Compressed: {OutputThumb.Entry.Length / (1024d * 1024):N2} MB";
    public bool ShowProgress => Status is not ("Complete" or "Failed" or "Cancelled");
    public void UpdateOutdated(string currentProfile) => IsOutdated = OutputThumb is not null && AppliedProfileKey != currentProfile;

    partial void OnOutputThumbChanged(ThumbnailItemViewModel? value)
    {
        OnPropertyChanged(nameof(OutputSizeText));
        OnPropertyChanged(nameof(HasOutput));
    }

    partial void OnStatusChanged(string value) => OnPropertyChanged(nameof(ShowProgress));
}

public sealed partial class CompressionViewModel : ViewModelBase, IDisposable
{
    private readonly AppServices _services;
    private readonly Stopwatch _clock = new();
    private readonly string _temporaryDirectory = Path.Combine(Path.GetTempPath(), "Photon", "Compression", Guid.NewGuid().ToString("N"));
    private CancellationTokenSource? _cts;
    private TaskCompletionSource _runCompletion = CompletedSource();

    [ObservableProperty] private bool _isRunning;
    [ObservableProperty] private bool _canFinalize;
    [ObservableProperty] private bool _canCompress = true;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _remaining = "Ready";
    [ObservableProperty] private int _photoMaxEdgePixels;
    [ObservableProperty] private int _videoCrf;
    [ObservableProperty] private string _videoPreset = "medium";
    [ObservableProperty] private int _concurrentJobs;
    [ObservableProperty] private int _discardGainLimitPercent;

    public CompressionViewModel(AppServices services, IReadOnlyList<FileEntry> entries)
    {
        _services = services;
        PhotoMaxEdgePixels = services.Settings.PhotoMaxEdgePixels;
        DiscardGainLimitPercent = services.Settings.CompressionDiscardGainLimitPercent;
        VideoCrf = services.Settings.VideoCompressionCrf;
        VideoPreset = services.Settings.VideoCompressionPreset;
        ConcurrentJobs = services.Settings.CompressionConcurrentJobs;
        foreach (var entry in entries.Where(e => ImageFormats.IsSupported(e.Extension)))
        {
            var thumb = new ThumbnailItemViewModel(entry, services.Thumbnails);
            thumb.AttachView();
            Rows.Add(new CompressionRowViewModel(entry, thumb));
        }
        RefreshOutdated();
    }

    public ObservableCollection<CompressionRowViewModel> Rows { get; } = [];
    public static IReadOnlyList<string> Presets { get; } = ["ultrafast", "superfast", "veryfast", "faster", "fast", "medium", "slow", "slower", "veryslow"];

    partial void OnPhotoMaxEdgePixelsChanged(int value) => RefreshOutdated();
    partial void OnVideoCrfChanged(int value) => RefreshOutdated();
    partial void OnVideoPresetChanged(string value) => RefreshOutdated();
    partial void OnDiscardGainLimitPercentChanged(int value) => UpdateAutomaticSelections();

    public async Task RunAsync()
    {
        if (IsRunning || Rows.Count == 0) return;
        _services.Settings.PhotoMaxEdgePixels = PhotoMaxEdgePixels;
        _services.Settings.CompressionDiscardGainLimitPercent = DiscardGainLimitPercent;
        _services.Settings.VideoCompressionCrf = VideoCrf;
        _services.Settings.VideoCompressionPreset = VideoPreset;
        _services.Settings.CompressionConcurrentJobs = ConcurrentJobs;
        _services.Store.Save();
        Directory.CreateDirectory(_temporaryDirectory);
        var pending = Rows.Where(row => row.OutputThumb is null || row.IsOutdated).ToList();
        foreach (var row in pending)
        {
            if (row.OutputThumb is not null)
            {
                row.OutputThumb.DetachView();
                row.OutputThumb = null;
                if (File.Exists(row.OutputPath)) File.Delete(row.OutputPath);
            }
            row.OutputPath = Path.Combine(_temporaryDirectory, $"{Guid.NewGuid():N}{(row.IsVideo ? ".mp4" : ".jpg")}");
            row.UseCompressed = false;
            row.Status = "Waiting";
            row.Error = "";
            row.Progress = 0;
            row.AppliedProfileKey = ProfileKey(row);
            row.UpdateOutdated(ProfileKey(row));
        }
        _cts = new CancellationTokenSource();
        _runCompletion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        IsRunning = true;
        CanCompress = false;
        CanFinalize = false;
        _clock.Restart();
        Remaining = "Starting...";
        var semaphore = new SemaphoreSlim(Math.Clamp(_services.Settings.CompressionConcurrentJobs, 1, 16));
        try
        {
            await Task.WhenAll(pending.Select(async row =>
            {
                await semaphore.WaitAsync(_cts.Token);
                try { await CompressOneAsync(row, _cts.Token); }
                finally { semaphore.Release(); UpdateOverall(); }
            }));
            Remaining = Rows.Any(r => r.Status.StartsWith("Failed", StringComparison.Ordinal))
                ? "Finished with errors"
                : $"Complete (total size: {FormatMegabytes(Rows.Sum(row => row.Entry.Length))} -> {FormatMegabytes(Rows.Sum(row => row.UseCompressed && row.OutputThumb is { } output ? output.Entry.Length : row.Entry.Length))})";
        }
        catch (OperationCanceledException) { Remaining = "Cancelled"; }
        finally
        {
            IsRunning = false;
            CanFinalize = Rows.Any(row => row.OutputThumb is not null);
            CanCompress = Rows.Any(row => row.OutputThumb is null || row.IsOutdated);
            semaphore.Dispose();
            _runCompletion.TrySetResult();
        }
    }

    private async Task CompressOneAsync(CompressionRowViewModel row, CancellationToken ct)
    {
        var input = row.Entry.Path;
        var sourcePath = Path.GetFullPath(input);
        if (!File.Exists(sourcePath)) throw new FileNotFoundException("The source file no longer exists.", sourcePath);
        var output = row.OutputPath;
        var extension = row.IsVideo ? ".mp4" : ".jpg";
        var partial = Path.Combine(_temporaryDirectory, $".{Guid.NewGuid():N}.partial{extension}");
        row.Status = "Compressing";
        try
        {
            if (row.IsVideo || !IsHeif(input))
            {
                var args = row.IsVideo ? VideoArguments(input, partial) : PhotoArguments(input, partial);
                await RunProcessAsync(_services.Settings.FfmpegPath ?? "ffmpeg", args, row, ct);
            }
            else
            {
                ImageDecoder.EncodeJpeg(sourcePath, partial, PhotoMaxEdgePixels);
            }
            if (!File.Exists(partial)) throw new IOException("FFmpeg did not create an output file.");
            if (row.IsVideo && new FileInfo(partial).Length >= row.Entry.Length)
            {
                File.Delete(partial);
                row.Status = "Compression did not reduce size; remuxing";
                await RunProcessAsync(_services.Settings.FfmpegPath ?? "ffmpeg",
                    ["-y", "-i", input, "-c", "copy", "-progress", "pipe:1", "-nostats", partial], row, ct);
                if (!File.Exists(partial)) throw new IOException("FFmpeg did not create a remuxed output file.");
            }
            row.Status = "Copying metadata";
            if (_services.ExifTool.Service is not { } exifTool) throw new IOException("ExifTool was not found. Set its path in Preferences → Metadata.");
            await exifTool.CopyMetadataFromAsync(sourcePath, partial, ct);
            File.Move(partial, output);
            var info = new FileInfo(output);
            var entry = new FileEntry(info.FullName, info.Name, info.Extension, info.Length, info.CreationTime, info.LastWriteTime);
            var thumbnail = new ThumbnailItemViewModel(entry, _services.Thumbnails);
            thumbnail.AttachView();
            row.OutputThumb = thumbnail;
            row.UseCompressed = ShouldKeepCompressed(row);
            row.AppliedProfileKey = ProfileKey(row);
            row.UpdateOutdated(ProfileKey(row));
            row.Error = "";
            row.Progress = 100;
            row.Status = "Complete";
            row.Remaining = "";
        }
        catch (OperationCanceledException) { row.Status = "Cancelled"; throw; }
        catch (Exception ex) { row.Status = "Failed"; row.Error = ex.Message; }
        finally { try { File.Delete(partial); } catch { } }
    }

    private List<string> VideoArguments(string input, string output)
    {
        var settings = _services.Settings;
        var args = new List<string> { "-y", "-i", input, "-c:v", "libx265", "-crf", settings.VideoCompressionCrf.ToString(CultureInfo.InvariantCulture),
            "-preset", settings.VideoCompressionPreset };
        args.AddRange(["-c:a", "aac", "-b:a", "128k", "-progress", "pipe:1", "-nostats", output]);
        return args;
    }

    private List<string> PhotoArguments(string input, string output) =>
        ["-y", "-i", input, "-vf", $"scale=w='min(iw,{_services.Settings.PhotoMaxEdgePixels})':h='min(ih,{_services.Settings.PhotoMaxEdgePixels})':force_original_aspect_ratio=decrease",
            "-frames:v", "1", "-q:v", "2", "-progress", "pipe:1", "-nostats", output];

    private static bool IsHeif(string path) => Path.GetExtension(path).ToLowerInvariant() is ".heic" or ".heif";

    private string ProfileKey(CompressionRowViewModel row) => row.IsVideo
        ? $"video:{VideoCrf}:{VideoPreset}"
        : $"photo:{PhotoMaxEdgePixels}";

    private bool ShouldKeepCompressed(CompressionRowViewModel row)
    {
        if (row.OutputThumb is null || row.Entry.Length <= 0) return true;
        var savingPercent = (row.Entry.Length - row.OutputThumb.Entry.Length) * 100.0 / row.Entry.Length;
        return savingPercent > DiscardGainLimitPercent;
    }

    private void UpdateAutomaticSelections()
    {
        _services.Settings.CompressionDiscardGainLimitPercent = DiscardGainLimitPercent;
        foreach (var row in Rows.Where(row => row.OutputThumb is not null))
            row.UseCompressed = ShouldKeepCompressed(row);
    }

    private void RefreshOutdated()
    {
        foreach (var row in Rows) row.UpdateOutdated(ProfileKey(row));
        CanCompress = !IsRunning && Rows.Any(row => row.OutputThumb is null || row.IsOutdated);
    }

    private async Task RunProcessAsync(string executable, IReadOnlyList<string> args, CompressionRowViewModel row,
        CancellationToken ct, bool reportProgress = true)
    {
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new IOException($"Could not start {executable}.");
        var stderr = process.StandardError.ReadToEndAsync();
        TimeSpan? duration = null;
        try
        {
            while (await process.StandardOutput.ReadLineAsync(ct) is { } line)
            {
                if (!reportProgress || !line.StartsWith("out_time_ms=", StringComparison.Ordinal)) continue;
                if (!long.TryParse(line.AsSpan("out_time_ms=".Length), out var micros)) continue;
                duration ??= await VideoInfo.GetDurationAsync(row.Entry.Path);
                if (duration is not { } total || total <= TimeSpan.Zero) continue;
                var value = Math.Clamp(micros / 1_000_000.0 / total.TotalSeconds * 100, 0, 99);
                row.Progress = value;
                var secondsLeft = value > 0.1 ? _clock.Elapsed.TotalSeconds * (100 - value) / value : 0;
                row.Remaining = secondsLeft > 0 ? FormatDuration(secondsLeft) : "Estimating...";
                UpdateOverall();
            }
            await process.WaitForExitAsync(ct);
        }
        catch
        {
            if (!process.HasExited) process.Kill(true);
            try { await process.WaitForExitAsync(); } catch { }
            throw;
        }
        var error = await stderr;
        if (process.ExitCode != 0)
        {
            var detail = error.Trim();
            throw new IOException(detail.Length == 0 ? $"{executable} exited with code {process.ExitCode}." : detail);
        }
    }

    private void UpdateOverall()
    {
        var completed = Rows.Count(r => r.Status == "Complete");
        Progress = Rows.Count == 0 ? 0 : (completed + Rows.Where(r => r.Status == "Compressing").Sum(r => r.Progress / 100)) * 100 / Rows.Count;
        var estimate = Progress > 0 ? TimeSpan.FromSeconds(_clock.Elapsed.TotalSeconds * (100 - Progress) / Progress) : (TimeSpan?)null;
        Remaining = estimate is { } eta ? $"Estimated remaining: {FormatDuration(eta.TotalSeconds)}" : "Estimating remaining time...";
    }

    private static string FormatDuration(double seconds)
    {
        var duration = TimeSpan.FromSeconds(Math.Ceiling(Math.Max(0, seconds)));
        return duration.TotalHours >= 1
            ? $"{(int)duration.TotalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}"
            : $"{duration.Minutes:00}:{duration.Seconds:00}";
    }

    private static string FormatMegabytes(long bytes) => $"{bytes / (1024d * 1024):N0} MB";

    public void Cancel() => _cts?.Cancel();

    public Task WaitForCompletionAsync() => _runCompletion.Task;

    private static TaskCompletionSource CompletedSource()
    {
        var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.SetResult();
        return source;
    }

    public void FinalizeOutputs(bool appendSuffix, string suffix, bool keepOriginal)
    {
        foreach (var row in Rows.Where(r => r.OutputThumb is not null))
        {
            if (!row.UseCompressed)
            {
                File.Delete(row.OutputPath);
                continue;
            }

            var source = Path.GetFullPath(row.Entry.Path);
            var extension = Path.GetExtension(row.OutputPath);
            var stem = Path.GetFileNameWithoutExtension(source);
            var destination = Path.Combine(Path.GetDirectoryName(source)!, stem + (appendSuffix ? suffix : "") + extension);
            if (PathKey.Equal(destination, row.OutputPath))
            {
                if (!keepOriginal && !PathKey.Equal(source, destination) && File.Exists(source)) File.Delete(source);
                continue;
            }
            if (File.Exists(destination) && !PathKey.Equal(destination, source))
                destination = UniqueDestination(destination);
            if (PathKey.Equal(destination, source))
            {
                if (keepOriginal) throw new IOException($"Enable the file name suffix to keep both {row.Name} and its compressed version.");
                var backup = source + ".photon-backup-" + Guid.NewGuid().ToString("N");
                var staged = source + ".photon-new-" + Guid.NewGuid().ToString("N") + extension;
                File.Move(source, backup);
                try
                {
                    File.Copy(row.OutputPath, staged);
                    File.Move(staged, destination);
                    File.Delete(backup);
                    File.Delete(row.OutputPath);
                }
                catch
                {
                    if (!File.Exists(source) && File.Exists(backup)) File.Move(backup, source);
                    try { File.Delete(staged); } catch { }
                    throw;
                }
            }
            else
            {
                File.Copy(row.OutputPath, destination);
                File.Delete(row.OutputPath);
                if (!keepOriginal && File.Exists(source)) File.Delete(source);
            }
            row.OutputPath = destination;
        }
        CanFinalize = false;
        CanCompress = false;
        try { if (Directory.Exists(_temporaryDirectory)) Directory.Delete(_temporaryDirectory, true); } catch { }
    }

    private static string UniqueDestination(string path)
    {
        var folder = Path.GetDirectoryName(path)!;
        var stem = Path.GetFileNameWithoutExtension(path);
        var extension = Path.GetExtension(path);
        for (var n = 2; ; n++)
        {
            var candidate = Path.Combine(folder, $"{stem}_{n}{extension}");
            if (!File.Exists(candidate)) return candidate;
        }
    }

    public void Dispose()
    {
        Cancel();
        foreach (var row in Rows)
        {
            row.SourceThumb.DetachView();
            row.OutputThumb?.DetachView();
        }
        _cts?.Dispose();
        try { if (Directory.Exists(_temporaryDirectory)) Directory.Delete(_temporaryDirectory, true); } catch { }
    }
}
