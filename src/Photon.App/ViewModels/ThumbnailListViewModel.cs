using CommunityToolkit.Mvvm.ComponentModel;
using Photon.App.Services;
using Photon.Core.IO;
using Photon.Core.Imaging;
using Photon.Core.Metadata;
using System.Security.Cryptography;
using System.Collections.Concurrent;

namespace Photon.App.ViewModels;

public sealed partial class ThumbnailListViewModel : ViewModelBase, ICurrentFileSource
{
    private const int DateBatchSize = 300;

    private readonly AppServices _services;
    private readonly bool _imagesOnly;
    private readonly Dictionary<string, ThumbnailItemViewModel> _byPath = new(PathKey.Comparer);
    private readonly Dictionary<string, DateTime> _dateTaken = new(PathKey.Comparer);
    private readonly Dictionary<string, int> _customOrder = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _dateAttempted = new(PathKey.Comparer);
    private readonly HashSet<string> _fastAttempted = new(PathKey.Comparer);
    private readonly Dictionary<ThumbnailItemViewModel, int> _indexOf = new();
    private List<ThumbnailItemViewModel> _all = [];
    private readonly HashSet<ThumbnailItemViewModel> _selection = [];
    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _dateCts;
    private CancellationTokenSource? _preloadCts;
    private bool _preloadStarted;
    private ThumbnailItemViewModel? _anchor;
    private List<ThumbnailItemViewModel> _folders = [];

    [ObservableProperty] private IReadOnlyList<ThumbnailItemViewModel> _items = [];
    [ObservableProperty] private IReadOnlyList<ThumbnailItemViewModel> _tiles = [];
    [ObservableProperty] private ThumbnailItemViewModel? _currentItem;
    [ObservableProperty] private string _path = "";
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private SortField _sortField;
    [ObservableProperty] private bool _sortAscending;
    [ObservableProperty] private int _selectedCount;
    [ObservableProperty] private int _taggedCount;
    [ObservableProperty] private long _selectedBytes;
    [ObservableProperty] private long _totalBytes;
    [ObservableProperty] private int _columns = 1;
    [ObservableProperty] private bool _showPhotos = true;
    [ObservableProperty] private bool _showVideos = true;
    [ObservableProperty] private bool _showTagged = true;
    [ObservableProperty] private bool _showUntagged = true;
    [ObservableProperty] private bool _includeSubfolders;
    private bool _suppressSubfolderReload;

    public ThumbnailListViewModel(AppServices services, bool imagesOnly = false)
    {
        _services = services;
        _imagesOnly = imagesOnly;
        _sortField = services.Settings.SortField;
        _sortAscending = services.Settings.SortAscending;
    }

    public event EventHandler<ThumbnailItemViewModel>? ItemActivated;
    public event EventHandler<string>? FolderActivated;
    public event EventHandler? SelectionChanged;

    public int TotalCount => Items.Count;
    public int FolderCount => _folders.Count;
    public int CurrentIndex => CurrentItem is { } c && _indexOf.TryGetValue(c, out var i) ? i : -1;
    public IEnumerable<ThumbnailItemViewModel> SelectedItems => Items.Where(i => i.IsSelected);
    public bool IsFiltered => !(ShowPhotos && ShowVideos && ShowTagged && ShowUntagged);

    partial void OnShowPhotosChanged(bool value) => ApplyFilter();
    partial void OnShowVideosChanged(bool value) => ApplyFilter();
    partial void OnShowTaggedChanged(bool value) => ApplyFilter();
    partial void OnShowUntaggedChanged(bool value) => ApplyFilter();

    partial void OnIncludeSubfoldersChanged(bool value)
    {
        if (!_suppressSubfolderReload && Path.Length > 0) _ = RefreshAsync();
    }

    public void ResetSubfolders()
    {
        _suppressSubfolderReload = true;
        IncludeSubfolders = false;
        _suppressSubfolderReload = false;
    }

    private bool IsShown(ThumbnailItemViewModel item) =>
        (item.IsVideo ? ShowVideos : ShowPhotos) && (item.IsTagged ? ShowTagged : ShowUntagged);

    private void ApplyFilter()
    {
        SetItems(_all);
        DropHiddenSelection();
        UpdateSelectionStats();
    }

    private void DropHiddenSelection()
    {
        foreach (var hidden in _selection.Where(i => !_indexOf.ContainsKey(i)).ToList()) RemoveFromSelection(hidden);
        if (CurrentItem is { } current && !_indexOf.ContainsKey(current)) CurrentItem = _selection.LastOrDefault();
    }

    public async Task LoadAsync(string path, bool keepSelection = false, bool startBackgroundWork = true)
    {
        _loadCts?.Cancel();
        _preloadCts?.Cancel();
        _preloadStarted = false;
        var cts = _loadCts = new CancellationTokenSource();
        var keep = keepSelection ? SelectedItems.Select(i => i.Entry.Path).ToList() : [];
        var keepCurrent = keepSelection ? CurrentItem?.Entry.Path : null;

        Path = path;
        IsLoading = true;
        Error = null;

        List<FileEntry> entries;
        List<FileEntry> folders = [];
        try
        {
            (entries, folders) = await Task.Run(() => (DirectoryScanner.ScanFiles(path, cts.Token, IncludeSubfolders), DirectoryScanner.ScanFolders(path, cts.Token)), cts.Token);
            if (_imagesOnly) entries = entries.Where(e => !ImageFormats.IsVideo(e.Extension)).ToList();
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            if (cts.IsCancellationRequested) return;
            entries = [];
            Error = ex is DirectoryNotFoundException ? "This folder does not exist." : ex.Message;
        }

        var previous = new Dictionary<string, ThumbnailItemViewModel>(_byPath, PathKey.Comparer);
        _byPath.Clear();
        var items = new List<ThumbnailItemViewModel>(entries.Count);
        foreach (var e in entries)
        {
            var vm = previous.TryGetValue(e.Path, out var old) && old.Entry == e
                ? old
                : new ThumbnailItemViewModel(e, _services.Thumbnails);
            _byPath[e.Path] = vm;
            items.Add(vm);
        }
        try { await LoadMetadataAsync(items, cts.Token); }
        catch (OperationCanceledException) { return; }

        _selection.Clear();
        _anchor = null;
        foreach (var i in items) i.IsSelected = false;
        TotalBytes = entries.Sum(e => e.Length);
        _folders = [.. folders.Select(f => new ThumbnailItemViewModel(f, _services.Thumbnails, isFolder: true))];
        if (SortField == SortField.DateTaken)
        {
            try { await EnsureFastDatesAsync(items, cts.Token); }
            catch (OperationCanceledException) { return; }
        }

        SetItems(Sort(items));

        if (keepSelection)
        {
            foreach (var p in keep)
                if (_byPath.TryGetValue(p, out var vm)) { vm.IsSelected = true; _selection.Add(vm); }
            CurrentItem = keepCurrent is not null && _byPath.TryGetValue(keepCurrent, out var c) ? c : _selection.FirstOrDefault();
            DropHiddenSelection();
        }
        else
        {
            CurrentItem = null;
        }

        IsLoading = false;
        UpdateSelectionStats();
        if (startBackgroundWork) StartBackgroundPreload();
    }

    public void StartBackgroundPreload()
    {
        if (!_preloadStarted) StartPreload();
        if (SortField == SortField.DateTaken) _ = LoadDatesAsync();
    }

    private void StartPreload()
    {
        _preloadCts?.Cancel();
        if (!_services.Settings.PreloadThumbnails) return;

        _preloadStarted = true;
        var cts = _preloadCts = new CancellationTokenSource();
        var entries = Items.Select(i => i.Entry).ToList();
        var thumbnails = _services.Thumbnails;
        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2), CancellationToken = cts.Token };
        _ = Task.Run(async () =>
        {
            try
            {
                await Parallel.ForEachAsync(entries, options, async (e, ct) => await thumbnails.PreloadAsync(e, ct));
            }
            catch
            {
            }
        });
    }

    public Task RefreshAsync() => LoadAsync(Path, keepSelection: true);

    public async Task RenameCurrentAsync()
    {
        if (CurrentItem is not { IsFolder: false } item) return;
        var name = await _services.Dialogs.PromptAsync("Rename file", "New file name:", item.Name, selectStemOnly: true);
        if (name is null) return;
        name = name.Trim();
        if (name.Length == 0 || name == item.Name) return;

        if (name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
        {
            await _services.Dialogs.ShowErrorAsync("Rename file", "The name contains characters that are not allowed.");
            return;
        }

        var target = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(item.Entry.Path) ?? Path, name);
        try
        {
            if (File.Exists(target) && !string.Equals(target, item.Entry.Path, StringComparison.OrdinalIgnoreCase))
                throw new IOException("A file with this name already exists.");
            File.Move(item.Entry.Path, target);
        }
        catch (Exception ex)
        {
            await _services.Dialogs.ShowErrorAsync("Rename file", ex.Message);
            return;
        }

        await RefreshAsync();
        SelectByPath(target);
    }

    public void ReloadThumbnails()
    {
        foreach (var i in Items) i.ReloadThumbnail();
        StartPreload();
    }

    public void LoadEntries(IReadOnlyList<FileEntry> entries)
    {
        _byPath.Clear();
        _selection.Clear();
        _anchor = null;
        var items = new List<ThumbnailItemViewModel>(entries.Count);
        foreach (var e in entries)
        {
            var vm = new ThumbnailItemViewModel(e, _services.Thumbnails);
            _byPath[e.Path] = vm;
            items.Add(vm);
        }

        TotalBytes = entries.Sum(e => e.Length);
        _folders = [];
        SetItems(items);
        CurrentItem = null;
        UpdateSelectionStats();
    }

    public void Select(ThumbnailItemViewModel item, bool ctrl, bool shift)
    {
        if (shift && _anchor is not null && _indexOf.TryGetValue(_anchor, out var a) && _indexOf.TryGetValue(item, out var b))
        {
            if (!ctrl) ClearSelection();
            for (var i = Math.Min(a, b); i <= Math.Max(a, b); i++)
                AddToSelection(Items[i]);
            CurrentItem = item;
        }
        else if (ctrl)
        {
            if (item.IsSelected) RemoveFromSelection(item);
            else AddToSelection(item);
            _anchor = item;
            CurrentItem = item.IsSelected ? item : _selection.LastOrDefault();
        }
        else
        {
            ClearSelection();
            AddToSelection(item);
            _anchor = item;
            CurrentItem = item;
        }

        UpdateSelectionStats();
    }

    public void SelectOnly(ThumbnailItemViewModel item) => Select(item, false, false);

    public void DeselectAll()
    {
        ClearSelection();
        _anchor = null;
        CurrentItem = null;
        UpdateSelectionStats();
    }

    public string? StatusMessage => IsLoading ? "Loading..."
        : Error is not null ? Error
        : Items.Count == 0 && _folders.Count == 0
            ? (_all.Count > 0 ? "No items match the filter." : "No supported images in this folder.")
            : null;

    public void SelectAll()
    {
        foreach (var i in Items) AddToSelection(i);
        CurrentItem ??= Items.FirstOrDefault();
        UpdateSelectionStats();
    }

    public void SelectByPath(string path)
    {
        if (_byPath.TryGetValue(path, out var item)) SelectOnly(item);
    }

    public void MoveCurrent(int delta, bool extend)
    {
        if (Items.Count == 0) return;
        var index = CurrentIndex < 0 ? (delta > 0 ? -1 : Items.Count) : CurrentIndex;
        var target = Items[Math.Clamp(index + delta, 0, Items.Count - 1)];
        Select(target, false, extend);
    }

    public void MoveTo(int index, bool extend)
    {
        if (Items.Count == 0) return;
        Select(Items[Math.Clamp(index, 0, Items.Count - 1)], false, extend);
    }

    public void Activate(ThumbnailItemViewModel item)
    {
        if (item.IsFolder) FolderActivated?.Invoke(this, item.Entry.Path);
        else ItemActivated?.Invoke(this, item);
    }

    public void SetSort(SortField field, bool ascending)
    {
        SortField = field;
        SortAscending = ascending;
        _services.Settings.SortField = field;
        _services.Settings.SortAscending = ascending;
        _services.Store.Save();
        if (field == SortField.DateTaken) _ = SortByDateAsync();
        else SetItems(Sort([.. _all]));
    }

    private async Task SortByDateAsync()
    {
        try { await EnsureFastDatesAsync(_all, CancellationToken.None); }
        catch { }
        if (SortField == SortField.DateTaken) SetItems(Sort([.. _all]));
        _ = LoadDatesAsync();
    }

    /// <summary>Fills in dates read straight from the file headers, so the first date sort does not wait for exiftool.</summary>
    private async Task EnsureFastDatesAsync(IReadOnlyList<ThumbnailItemViewModel> items, CancellationToken ct)
    {
        var pending = items.Select(i => i.Entry.Path)
            .Where(p => !_fastAttempted.Contains(p) && !_dateAttempted.Contains(p)).ToList();
        if (pending.Count == 0) return;
        var found = await Task.Run(() => FastDateReader.ReadAll(pending, ct), ct);
        foreach (var path in pending) _fastAttempted.Add(path);
        foreach (var (path, date) in found)
            if (!_dateAttempted.Contains(path)) _dateTaken[path] = date;
    }

    private List<ThumbnailItemViewModel> Sort(List<ThumbnailItemViewModel> items)
    {
        if (SortField == SortField.Custom) return ApplyCustomSort(items);
        var cmp = FileComparers.Create(SortField, SortAscending, e => _dateTaken.TryGetValue(e.Path, out var d) ? d : e.Modified.ToUniversalTime());
        items.Sort((a, b) => cmp.Compare(a.Entry, b.Entry));
        return items;
    }

    private List<ThumbnailItemViewModel> ApplyCustomSort(List<ThumbnailItemViewModel> items)
    {
        items.Sort((a, b) =>
        {
            var ai = 0;
            var bi = 0;
            var hasA = a.ContentHash is { } ah && _customOrder.TryGetValue(ah, out ai);
            var hasB = b.ContentHash is { } bh && _customOrder.TryGetValue(bh, out bi);
            if (hasA && hasB) return ai.CompareTo(bi);
            if (hasA) return -1;
            if (hasB) return 1;
            return NaturalComparer.Instance.Compare(a.Name, b.Name);
        });
        return items;
    }

    public async Task ReorderFilesAsync(IEnumerable<string> paths, string targetPath, bool after)
    {
        var movingPaths = paths.ToHashSet(PathKey.Comparer);
        if (movingPaths.Count == 0 || !PathKey.Equal(System.IO.Path.GetDirectoryName(targetPath), Path)) return;
        var moving = _all.Where(i => movingPaths.Contains(i.Entry.Path)).ToList();
        if (moving.Count == 0 || moving.Any(i => !PathKey.Equal(System.IO.Path.GetDirectoryName(i.Entry.Path), Path))) return;
        var target = _all.FirstOrDefault(i => PathKey.Equal(i.Entry.Path, targetPath));
        if (target is null || moving.Contains(target)) return;
        var reordered = _all.Where(i => !movingPaths.Contains(i.Entry.Path)).ToList();
        var index = reordered.IndexOf(target) + (after ? 1 : 0);
        reordered.InsertRange(index, moving);
        SortField = SortField.Custom;
        SortAscending = true;
        _services.Settings.SortField = SortField.Custom;
        _services.Settings.SortAscending = true;
        _services.Store.Save();
        SetItems(reordered);
        try
        {
            await SaveMetadataAsync();
        }
        catch (Exception ex)
        {
            _ = _services.Dialogs.ShowErrorAsync("Save custom sort", ex.Message);
        }
    }

    /// <summary>Tags or untags the item and, when it is selected, every selected item with it, all to the opposite of the item's state.</summary>
    public async Task ToggleTagAsync(ThumbnailItemViewModel item, bool singleItem = false)
    {
        if (item.IsFolder || !_indexOf.ContainsKey(item)) return;
        var targets = item.IsSelected && !singleItem ? SelectedItems.Where(i => !i.IsFolder).ToList() : [item];
        var value = !item.IsTagged;
        var previous = targets.ToDictionary(t => t, t => t.IsTagged);
        foreach (var target in targets) target.IsTagged = value;
        try { await SaveMetadataAsync(); }
        catch (Exception ex)
        {
            foreach (var (target, old) in previous) target.IsTagged = old;
            await _services.Dialogs.ShowErrorAsync("Save photo tags", ex.Message);
        }

        UpdateTaggedCount();
        if (IsFiltered && !singleItem) ApplyFilter();
    }

    private async Task LoadMetadataAsync(IReadOnlyList<ThumbnailItemViewModel> items, CancellationToken ct)
    {
        _customOrder.Clear();
        foreach (var item in items) item.IsTagged = false;
        var file = CustomSortPath();
        if (!File.Exists(file))
        {
            foreach (var item in items) item.ContentHash = null;
            return;
        }

        var rows = File.ReadAllLines(file).Select((line, index) => ParseMetadataRow(line, index))
            .Where(row => row is not null).Select(row => row!).ToList();
        var hashes = await HashItemsAsync(items, ct);
        var itemByName = items.ToDictionary(i => i.Name, PathKey.Comparer);
        var tagged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            var hash = row.Hash;
            if (hash is null && itemByName.TryGetValue(row.LegacyName!, out var legacyItem)) hash = legacyItem.ContentHash;
            if (hash is null) continue;
            _customOrder.TryAdd(hash, row.Index);
            if (row.Tagged) tagged.Add(hash);
        }
        foreach (var item in items)
            item.IsTagged = item.ContentHash is { } hash && tagged.Contains(hash);
    }

    private async Task SaveMetadataAsync()
    {
        await HashItemsAsync(_all, CancellationToken.None);
        if (SortField != SortField.Custom) await EnsureDateTakenAsync();
        var ordered = SortField == SortField.Custom
            ? _all.ToList()
            : _all.OrderBy(i => _dateTaken.TryGetValue(i.Entry.Path, out var date) ? date : i.Entry.Modified.ToUniversalTime())
                .ThenBy(i => i.Name, NaturalComparer.Instance).ToList();
        var lines = ordered.Select(item => item.ContentHash is { } hash
            ? hash + (item.IsTagged ? " [T]" : "")
            : throw new IOException($"Could not hash {item.Name}."));
        File.WriteAllLines(CustomSortPath(), lines);
        _customOrder.Clear();
        var index = 0;
        foreach (var item in ordered)
            if (item.ContentHash is { } hash) _customOrder.TryAdd(hash, index++);
    }

    private async Task EnsureDateTakenAsync()
    {
        var exif = _services.ExifTool.Service;
        if (exif is null) return;
        var pending = _all.Select(i => i.Entry.Path).Where(path => !_dateAttempted.Contains(path)).ToList();
        foreach (var chunk in pending.Chunk(DateBatchSize))
            await StoreExifDatesAsync(exif, chunk, CancellationToken.None);
    }

    // Exiftool is the reference: a date it finds replaces the fast one, and a file it finds none for loses the fast guess.
    private async Task StoreExifDatesAsync(ExifToolService exif, string[] chunk, CancellationToken ct)
    {
        var dates = await exif.ReadSortDatesAsync(chunk, ct);
        foreach (var path in chunk)
        {
            _dateAttempted.Add(path);
            if (dates.TryGetValue(path, out var date)) _dateTaken[path] = date;
            else _dateTaken.Remove(path);
        }
    }

    private static async Task<ConcurrentDictionary<ThumbnailItemViewModel, string>> HashItemsAsync(
        IReadOnlyList<ThumbnailItemViewModel> items, CancellationToken ct)
    {
        var results = new ConcurrentDictionary<ThumbnailItemViewModel, string>();
        await Parallel.ForEachAsync(items, new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 8),
            CancellationToken = ct,
        }, async (item, token) =>
        {
            if (item.ContentHash is { Length: 64 } known) { results[item] = known; return; }
            await using var stream = new FileStream(item.Entry.Path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
            results[item] = Convert.ToHexString(await SHA256.HashDataAsync(stream, token));
        });
        foreach (var (item, hash) in results) item.ContentHash = hash;
        return results;
    }

    private static MetadataRow? ParseMetadataRow(string line, int index)
    {
        var value = line.Trim();
        if (value.Length == 0) return null;
        var tagged = value.EndsWith(" [T]", StringComparison.Ordinal);
        if (tagged) value = value[..^4];
        if (value.Length == 64 && value.All(Uri.IsHexDigit)) return new MetadataRow(value, null, tagged, index);
        return new MetadataRow(null, value, tagged, index);
    }

    private sealed record MetadataRow(string? Hash, string? LegacyName, bool Tagged, int Index);

    private string CustomSortPath()
    {
        var name = System.IO.Path.GetFileName(_services.Settings.CustomSortFileName);
        if (string.IsNullOrWhiteSpace(name)) name = ".photon.ini";
        return System.IO.Path.Combine(Path, name);
    }

    private void SetItems(List<ThumbnailItemViewModel> sorted)
    {
        _all = sorted;
        var visible = IsFiltered ? sorted.Where(IsShown).ToList() : sorted;
        _indexOf.Clear();
        for (var i = 0; i < visible.Count; i++) _indexOf[visible[i]] = i;
        Items = visible;
        Tiles = [.. _folders, .. visible];
        TotalBytes = visible.Sum(i => i.Entry.Length);
        UpdateTaggedCount();
        OnPropertyChanged(nameof(IsFiltered));
        OnPropertyChanged(nameof(FolderCount));
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(CurrentIndex));
    }

    private void UpdateTaggedCount() => TaggedCount = Items.Count(i => i.IsTagged);

    private async Task LoadDatesAsync()
    {
        _dateCts?.Cancel();
        var cts = _dateCts = new CancellationTokenSource();
        var exif = _services.ExifTool.Service;
        if (exif is null) return;

        var pending = _all.Select(i => i.Entry.Path).Where(p => !_dateAttempted.Contains(p)).ToList();
        if (pending.Count == 0) return;

        try
        {
            foreach (var chunk in pending.Chunk(DateBatchSize))
                await StoreExifDatesAsync(exif, chunk, cts.Token);
        }
        catch
        {
            return;
        }

        if (cts.IsCancellationRequested || SortField != SortField.DateTaken) return;
        var sorted = Sort([.. _all]);
        if (!sorted.SequenceEqual(_all)) SetItems(sorted);
    }

    private void AddToSelection(ThumbnailItemViewModel item)
    {
        if (_selection.Add(item)) item.IsSelected = true;
    }

    private void RemoveFromSelection(ThumbnailItemViewModel item)
    {
        if (_selection.Remove(item)) item.IsSelected = false;
    }

    private void ClearSelection()
    {
        foreach (var i in _selection) i.IsSelected = false;
        _selection.Clear();
    }

    private void UpdateSelectionStats()
    {
        SelectedCount = _selection.Count;
        SelectedBytes = _selection.Sum(i => i.Entry.Length);
        OnPropertyChanged(nameof(CurrentIndex));
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnCurrentItemChanged(ThumbnailItemViewModel? value) => OnPropertyChanged(nameof(CurrentIndex));

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(StatusMessage));

    partial void OnErrorChanged(string? value) => OnPropertyChanged(nameof(StatusMessage));

    partial void OnItemsChanged(IReadOnlyList<ThumbnailItemViewModel> value) => OnPropertyChanged(nameof(StatusMessage));
}

