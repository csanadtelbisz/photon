using CommunityToolkit.Mvvm.ComponentModel;
using Photon.App.Services;
using Photon.Core.IO;

namespace Photon.App.ViewModels;

public sealed partial class ThumbnailListViewModel : ViewModelBase, ICurrentFileSource
{
    private const int DateBatchSize = 300;

    private readonly AppServices _services;
    private readonly Dictionary<string, ThumbnailItemViewModel> _byPath = new(PathKey.Comparer);
    private readonly Dictionary<string, DateTime> _dateTaken = new(PathKey.Comparer);
    private readonly HashSet<string> _dateAttempted = new(PathKey.Comparer);
    private readonly Dictionary<ThumbnailItemViewModel, int> _indexOf = new();
    private readonly HashSet<ThumbnailItemViewModel> _selection = [];
    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _dateCts;
    private CancellationTokenSource? _preloadCts;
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
    [ObservableProperty] private long _selectedBytes;
    [ObservableProperty] private long _totalBytes;
    [ObservableProperty] private int _columns = 1;

    public ThumbnailListViewModel(AppServices services)
    {
        _services = services;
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

    public async Task LoadAsync(string path, bool keepSelection = false)
    {
        _loadCts?.Cancel();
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
            (entries, folders) = await Task.Run(() => (DirectoryScanner.ScanFiles(path, cts.Token), DirectoryScanner.ScanFolders(path, cts.Token)), cts.Token);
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

        _selection.Clear();
        _anchor = null;
        foreach (var i in items) i.IsSelected = false;
        TotalBytes = entries.Sum(e => e.Length);
        _folders = [.. folders.Select(f => new ThumbnailItemViewModel(f, _services.Thumbnails, isFolder: true))];
        SetItems(Sort(items));

        if (keepSelection)
        {
            foreach (var p in keep)
                if (_byPath.TryGetValue(p, out var vm)) { vm.IsSelected = true; _selection.Add(vm); }
            CurrentItem = keepCurrent is not null && _byPath.TryGetValue(keepCurrent, out var c) ? c : _selection.FirstOrDefault();
        }
        else
        {
            CurrentItem = null;
        }

        IsLoading = false;
        UpdateSelectionStats();
        StartPreload();
        if (SortField == SortField.DateTaken) _ = LoadDatesAsync();
    }

    private void StartPreload()
    {
        _preloadCts?.Cancel();
        if (!_services.Settings.PreloadThumbnails) return;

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
        : Items.Count == 0 && _folders.Count == 0 ? "No supported images in this folder." : null;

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
        SetItems(Sort([.. Items]));
        if (field == SortField.DateTaken) _ = LoadDatesAsync();
    }

    private List<ThumbnailItemViewModel> Sort(List<ThumbnailItemViewModel> items)
    {
        var cmp = FileComparers.Create(SortField, SortAscending, e => _dateTaken.TryGetValue(e.Path, out var d) ? d : e.Modified);
        items.Sort((a, b) => cmp.Compare(a.Entry, b.Entry));
        return items;
    }

    private void SetItems(List<ThumbnailItemViewModel> sorted)
    {
        _indexOf.Clear();
        for (var i = 0; i < sorted.Count; i++) _indexOf[sorted[i]] = i;
        Items = sorted;
        Tiles = [.. _folders, .. sorted];
        OnPropertyChanged(nameof(FolderCount));
        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(CurrentIndex));
    }

    private async Task LoadDatesAsync()
    {
        _dateCts?.Cancel();
        var cts = _dateCts = new CancellationTokenSource();
        var exif = _services.ExifTool.Service;
        if (exif is null) return;

        var pending = Items.Select(i => i.Entry.Path).Where(p => !_dateAttempted.Contains(p)).ToList();
        if (pending.Count == 0) return;

        try
        {
            foreach (var chunk in pending.Chunk(DateBatchSize))
            {
                var dates = await exif.ReadDatesAsync(chunk, cts.Token);
                foreach (var p in chunk) _dateAttempted.Add(p);
                foreach (var (k, v) in dates) _dateTaken[k] = v;
            }
        }
        catch
        {
            return;
        }

        if (!cts.IsCancellationRequested && SortField == SortField.DateTaken)
            SetItems(Sort([.. Items]));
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

