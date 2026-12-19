using System.Collections.ObjectModel;
using System.Threading.Channels;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Photon.App.Services;
using Photon.Core.IO;
using Photon.Core.Sync;

namespace Photon.App.ViewModels;

// Drives the Synchronization dialog: compares two folders in the background,
// filters the result rows, and runs copy / metadata-copy operations on them.
public sealed partial class SyncViewModel : ViewModelBase, IDisposable
{
    public enum Direction { LeftToRight, RightToLeft }

    private readonly AppServices _services;
    private readonly HashCache _cache = new();
    private readonly List<SyncRowViewModel> _all = new();
    private CancellationTokenSource? _compareCts;
    private CancellationTokenSource? _opCts;

    [ObservableProperty] private string _leftPath;
    [ObservableProperty] private string _rightPath;
    [ObservableProperty] private bool _includeSubfolders;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private double _progress;

    [ObservableProperty] private bool _showOnlyLeft = true;
    [ObservableProperty] private bool _showOnlyRight = true;
    [ObservableProperty] private bool _showEqual;
    [ObservableProperty] private bool _showMetadata = true;
    [ObservableProperty] private bool _showCompression = true;
    [ObservableProperty] private bool _showDifferent = true;

    [ObservableProperty] private string _countsText = "";

    public SyncViewModel(AppServices services, string? leftPath, string? rightPath)
    {
        _services = services;
        _leftPath = leftPath ?? "";
        _rightPath = rightPath ?? "";
    }

    public ObservableCollection<SyncRowViewModel> Rows { get; } = new();

    // Supplied by the window: a folder picker and a confirmation dialog bound to the owner.
    public Func<string, Task<string?>>? PickFolderAsync { get; set; }
    public Func<string, string, Task<bool>>? ConfirmAsync { get; set; }

    public async Task PickLeftAsync()
    {
        if (PickFolderAsync is { } pick && await pick(LeftPath) is { } p) LeftPath = p;
    }

    public async Task PickRightAsync()
    {
        if (PickFolderAsync is { } pick && await pick(RightPath) is { } p) RightPath = p;
    }

    [RelayCommand]
    public async Task CompareAsync()
    {
        if (IsBusy) return;
        if (!await ValidatePathsAsync()) return;

        _compareCts?.Cancel();
        var cts = _compareCts = new CancellationTokenSource();
        IsBusy = true;
        Progress = 0;
        Status = "Comparing...";

        var left = LeftPath;
        var right = RightPath;
        var recurse = IncludeSubfolders;
        try
        {
            _all.Clear();
            Rows.Clear();
            UpdateCounts();

            var comparer = new FolderComparer(_cache);
            var channel = Channel.CreateUnbounded<(SyncPair Pair, int Done, int Total)>();
            var producer = Task.Run(() =>
            {
                try
                {
                    comparer.Compare(left, right, recurse, (p, d, t) => channel.Writer.TryWrite((p, d, t)), cts.Token);
                    channel.Writer.TryComplete();
                }
                catch (Exception ex)
                {
                    channel.Writer.TryComplete(ex);
                }
            });

            var count = 0;
            await foreach (var (pair, done, total) in channel.Reader.ReadAllAsync())
            {
                var row = new SyncRowViewModel(pair, _services.Thumbnails);
                InsertSorted(_all, row);
                if (Passes(row.Category)) InsertSorted(Rows, row);
                Progress = done * 100.0 / total;
                Status = $"Comparing {done} / {total}";

                if (++count % 32 != 0) continue;
                UpdateCounts();
                await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            }

            await producer;
            UpdateCounts();
            Status = $"Compared {_all.Count} file(s).";
        }
        catch (OperationCanceledException)
        {
            Status = "Comparison cancelled.";
        }
        catch (Exception ex)
        {
            await _services.Dialogs.ShowErrorAsync("Compare failed", ex.Message);
            Status = "Comparison failed.";
        }
        finally
        {
            IsBusy = false;
            Progress = 0;
        }
    }

    [RelayCommand]
    public void Cancel()
    {
        _compareCts?.Cancel();
        _opCts?.Cancel();
    }

    private async Task<bool> ValidatePathsAsync()
    {
        foreach (var (label, path) in new[] { ("Left", LeftPath), ("Right", RightPath) })
        {
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            {
                await _services.Dialogs.ShowErrorAsync("Folder not found", $"The {label.ToLowerInvariant()} folder does not exist:\n{path}");
                return false;
            }
        }

        return true;
    }

    private static void InsertSorted(IList<SyncRowViewModel> list, SyncRowViewModel row)
    {
        int lo = 0, hi = list.Count;
        while (lo < hi)
        {
            var mid = (lo + hi) / 2;
            if (PathKey.Comparer.Compare(list[mid].RelativePath, row.RelativePath) <= 0) lo = mid + 1;
            else hi = mid;
        }

        list.Insert(lo, row);
    }

    private bool Passes(SyncCategory c) => c switch
    {
        SyncCategory.OnlyLeft => ShowOnlyLeft,
        SyncCategory.OnlyRight => ShowOnlyRight,
        SyncCategory.Equal => ShowEqual,
        SyncCategory.SameImageDifferentMetadata => ShowMetadata,
        SyncCategory.SameImageDifferentCompression => ShowCompression,
        _ => ShowDifferent,
    };

    private void ApplyFilters()
    {
        Rows.Clear();
        foreach (var r in _all)
            if (Passes(r.Category)) Rows.Add(r);
        UpdateCounts();
    }

    private void UpdateCounts()
    {
        var g = _all.GroupBy(r => r.Category).ToDictionary(x => x.Key, x => x.Count());
        int C(SyncCategory c) => g.TryGetValue(c, out var n) ? n : 0;
        CountsText =
            $"Listed {Rows.Count} / {_all.Count}   " +
            $"only-left {C(SyncCategory.OnlyLeft)}, only-right {C(SyncCategory.OnlyRight)}, " +
            $"equal {C(SyncCategory.Equal)}, metadata {C(SyncCategory.SameImageDifferentMetadata)}, " +
            $"compression {C(SyncCategory.SameImageDifferentCompression)}, different {C(SyncCategory.Different)}";
    }

    partial void OnShowOnlyLeftChanged(bool value) => ApplyFiltersIfLoaded();
    partial void OnShowOnlyRightChanged(bool value) => ApplyFiltersIfLoaded();
    partial void OnShowEqualChanged(bool value) => ApplyFiltersIfLoaded();
    partial void OnShowMetadataChanged(bool value) => ApplyFiltersIfLoaded();
    partial void OnShowCompressionChanged(bool value) => ApplyFiltersIfLoaded();
    partial void OnShowDifferentChanged(bool value) => ApplyFiltersIfLoaded();

    private void ApplyFiltersIfLoaded()
    {
        if (_all.Count > 0) ApplyFilters();
    }

    // Row-level operations ---------------------------------------------------

    public Task CopyRowAsync(SyncRowViewModel row, Direction dir) => RunOperationAsync([row], dir, metadataOnly: false, confirm: false);

    public Task MetadataRowAsync(SyncRowViewModel row, Direction dir) => RunOperationAsync([row], dir, metadataOnly: true, confirm: false);

    // Bottom-bar operations on the currently listed rows ---------------------

    public Task CopyAllAsync(Direction dir) => RunOperationAsync(EligibleCopy(dir), dir, metadataOnly: false, confirm: true);

    public Task MetadataAllAsync(Direction dir) => RunOperationAsync(EligibleMetadata(), dir, metadataOnly: true, confirm: true);

    private List<SyncRowViewModel> EligibleCopy(Direction dir) =>
        Rows.Where(r => dir == Direction.LeftToRight ? r.HasLeft : r.HasRight).ToList();

    private List<SyncRowViewModel> EligibleMetadata() =>
        Rows.Where(r => r.HasLeft && r.HasRight).ToList();

    private async Task RunOperationAsync(IReadOnlyList<SyncRowViewModel> rows, Direction dir, bool metadataOnly, bool confirm)
    {
        if (IsBusy || rows.Count == 0) return;

        if (metadataOnly && _services.ExifTool.Service is null)
        {
            await _services.Dialogs.ShowErrorAsync("ExifTool unavailable",
                "Metadata can only be copied when ExifTool is configured. Set its path in the main window first.");
            return;
        }

        if (confirm && ConfirmAsync is { } ask)
        {
            var arrow = dir == Direction.LeftToRight ? "left -> right" : "right -> left";
            var kind = metadataOnly ? "Copy metadata only" : "Copy files";
            var overwrite = metadataOnly ? "" : " Existing files on the destination side will be overwritten.";
            if (!await ask($"{kind} ({arrow})", $"{rows.Count} file(s) will be processed {arrow}.{overwrite}"))
                return;
        }

        _opCts?.Cancel();
        var cts = _opCts = new CancellationTokenSource();
        IsBusy = true;
        Progress = 0;
        Status = metadataOnly ? "Copying metadata..." : "Copying files...";

        var failures = new List<string>();
        var exif = _services.ExifTool.Service;
        var affected = new List<SyncRowViewModel>();

        try
        {
            for (var i = 0; i < rows.Count; i++)
            {
                cts.Token.ThrowIfCancellationRequested();
                var row = rows[i];
                try
                {
                    await ApplyOneAsync(row, dir, metadataOnly, exif, cts.Token);
                    affected.Add(row);
                }

                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    failures.Add($"{row.RelativePath}: {ex.Message}");
                }

                Progress = (i + 1) * 100.0 / rows.Count;
            }
        }
        catch (OperationCanceledException)
        {
            Status = "Operation cancelled.";
        }
        finally
        {
            IsBusy = false;
            Progress = 0;
        }

        await ReclassifyAsync(affected);
        ApplyFilters();
        Status = $"Processed {affected.Count} file(s)" + (failures.Count > 0 ? $", {failures.Count} failed." : ".");

        if (failures.Count > 0)
        {
            var shown = failures.Take(20);
            var more = failures.Count > 20 ? $"\n... and {failures.Count - 20} more." : "";
            await _services.Dialogs.ShowErrorAsync("Some files failed", string.Join("\n", shown) + more);
        }
    }

    private async Task ApplyOneAsync(SyncRowViewModel row, Direction dir, bool metadataOnly,
        Photon.Core.Metadata.ExifToolService? exif, CancellationToken ct)
    {
        var source = dir == Direction.LeftToRight ? row.Left : row.Right;
        var destEntry = dir == Direction.LeftToRight ? row.Right : row.Left;

        if (metadataOnly)
        {
            if (source is null || destEntry is null) return;
            await exif!.CopyMetadataAsync(source.Path, destEntry.Path, ct);
            return;
        }

        if (source is null) return;
        // The destination side may be absent; mirror the source under the opposite root.
        var destRoot = dir == Direction.LeftToRight ? RightPath : LeftPath;
        var destPath = destEntry?.Path ?? Path.Combine(destRoot, row.RelativePath);
        await Task.Run(() => SyncFileOps.Copy(source.Path, destPath), ct);
    }

    private async Task ReclassifyAsync(IReadOnlyList<SyncRowViewModel> rows)
    {
        if (rows.Count == 0) return;
        var left = LeftPath;
        var right = RightPath;
        var cache = new HashCache();
        var comparer = new FolderComparer(cache);

        foreach (var row in rows)
        {
            var l = Reload(left, row.RelativePath);
            var r = Reload(right, row.RelativePath);
            var pair = await Task.Run(() => new SyncPair(row.RelativePath, l, r, comparer.Classify(l, r)));
            row.UpdatePair(pair);
        }
    }

    private static FileEntry? Reload(string root, string rel)
    {
        var full = Path.Combine(root, rel);
        if (!File.Exists(full)) return null;
        var f = new FileInfo(full);
        return new FileEntry(f.FullName, f.Name, f.Extension, f.Length, f.CreationTime, f.LastWriteTime);
    }

    public void Dispose()
    {
        _compareCts?.Cancel();
        _opCts?.Cancel();
        foreach (var r in Rows) r.Detach();
    }
}
