using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Photon.App.Services;
using Photon.Core.Imaging;
using Photon.Core.IO;
using Photon.Core.Metadata;
using Photon.Core.Tools;

namespace Photon.App.ViewModels;

public sealed record TzOption(TimeSpan Offset, string Label);

public sealed partial class TzItemViewModel : ViewModelBase
{
    private readonly TimezoneEditorViewModel _owner;

    public TzItemViewModel(int index, ThumbnailItemViewModel thumb, TimeInfo info, TimezoneEditorViewModel owner)
    {
        Index = index;
        Thumb = thumb;
        Info = info;
        _owner = owner;
    }

    public int Index { get; }
    public ThumbnailItemViewModel Thumb { get; }
    public TimeInfo Info { get; }
    public bool IsVideo => Thumb.IsVideo;
    public string Name => Thumb.Name;
    public bool HasDate => Info.Taken is not null;
    public string TimeText => Info.Taken is { } t ? t.ToString("G", CultureInfo.CurrentCulture) : "no date";

    public bool ShowGap => !_owner.Core.IsFirstInBlock(Index);
    public bool CanMoveNext => _owner.Core.CanMoveToNext(Index);
    public bool ShowMissingClock => Info.Offset is null;
    public bool ShowAdd => HasDate && _owner.Core.StatusOf(Index) == TimezoneStatus.Added;
    public bool ShowSame => HasDate && _owner.Core.StatusOf(Index) == TimezoneStatus.Same;
    public bool ShowDifferent => HasDate && _owner.Core.StatusOf(Index) == TimezoneStatus.Different;

    public string ClockTooltip => HasDate ? "The metadata has no time zone offset." : "The metadata has no date, so no time zone can be saved.";

    public string StoredText => Info.Offset is { } o ? $"UTC{ExifTime.FormatOffset(o)}" : "none";

    public void Refresh()
    {
        foreach (var name in new[]
        {
            nameof(ShowGap), nameof(CanMoveNext), nameof(ShowAdd), nameof(ShowSame), nameof(ShowDifferent),
        })
            OnPropertyChanged(name);
    }
}

public sealed partial class TzBlockViewModel : ViewModelBase
{
    private readonly TimezoneEditorViewModel _owner;
    private bool _syncing;

    [ObservableProperty] private TzOption? _option;
    [ObservableProperty] private bool _canDelete;

    public TzBlockViewModel(TimezoneEditorViewModel owner, TimezoneBlock core)
    {
        _owner = owner;
        Core = core;
        Items.CollectionChanged += (_, _) => OnPropertyChanged(nameof(CountText));
        SetOption(core.Offset);
    }

    public TimezoneBlock Core { get; }
    public ObservableCollection<TzItemViewModel> Items { get; } = [];
    public IReadOnlyList<TzOption> Options => _owner.Options;
    public string CountText => Items.Count == 1 ? "1 file" : $"{Items.Count} files";

    public void SetOption(TimeSpan offset)
    {
        _syncing = true;
        Option = _owner.Options.FirstOrDefault(o => o.Offset == offset);
        _syncing = false;
    }

    partial void OnOptionChanged(TzOption? value)
    {
        if (_syncing || value is null) return;
        Core.Offset = value.Offset;
        _owner.OffsetsChanged();
    }

    [RelayCommand]
    private void Delete() => _owner.DeleteBlock(this);

    public void SyncItems(IReadOnlyList<TzItemViewModel> target)
    {
        var wanted = target.ToHashSet();
        for (var i = Items.Count - 1; i >= 0; i--)
            if (!wanted.Contains(Items[i])) Items.RemoveAt(i);

        for (var i = 0; i < target.Count; i++)
        {
            if (i < Items.Count && ReferenceEquals(Items[i], target[i])) continue;
            var existing = Items.IndexOf(target[i]);
            if (existing >= 0) Items.Move(existing, i);
            else Items.Insert(i, target[i]);
        }
    }
}

public sealed partial class TimezoneEditorViewModel : ViewModelBase, IDisposable
{
    private readonly AppServices _services;
    private List<TzItemViewModel> _items = [];
    private bool _loaded;

    [ObservableProperty] private bool _isLoading = true;
    [ObservableProperty] private bool _isSaving;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _summary = "Reading metadata...";
    [ObservableProperty] private int _changedCount;

    public TimezoneEditorViewModel(AppServices services) => _services = services;

    public TimezoneBlocks Core { get; private set; } = new([], TimeSpan.Zero);
    public ObservableCollection<TzBlockViewModel> Blocks { get; } = [];
    public IReadOnlyList<TzOption> Options { get; private set; } = [];

    public bool CanSave => _loaded && !IsSaving && ChangedCount > 0;

    partial void OnChangedCountChanged(int value) => OnPropertyChanged(nameof(CanSave));

    partial void OnIsSavingChanged(bool value) => OnPropertyChanged(nameof(CanSave));

    public async Task LoadAsync(IReadOnlyList<FileEntry> entries, CancellationToken ct = default)
    {
        var exif = _services.ExifTool.Service;
        var infos = new Dictionary<string, TimeInfo>(PathKey.Comparer);
        if (exif is not null)
        {
            foreach (var chunk in entries.Select(e => e.Path).Chunk(200))
            {
                ct.ThrowIfCancellationRequested();
                foreach (var (k, v) in await exif.ReadTimeInfoAsync(chunk, ct)) infos[k] = v;
                Summary = $"Reading metadata... {Math.Min(infos.Count, entries.Count)} / {entries.Count}";
            }
        }

        _items = entries
            .Select((e, i) => new TzItemViewModel(i, new ThumbnailItemViewModel(e, _services.Thumbnails),
                infos.GetValueOrDefault(PathKey.Normalize(e.Path)) ?? TimeInfo.Empty, this))
            .ToList();

        var stored = _items.Select(i => i.Info.Offset).ToList();
        var firstDate = _items.Select(i => i.Info.Taken).FirstOrDefault(d => d is not null);
        var fallback = firstDate is { } d ? TimeZoneInfo.Local.GetUtcOffset(d) : TimeZoneInfo.Local.BaseUtcOffset;
        Options = BuildOptions(stored.Where(o => o is not null).Select(o => o!.Value).Append(fallback));
        Core = new TimezoneBlocks(stored, fallback);
        _loaded = true;
        Reconcile();
        IsLoading = false;
    }

    private static List<TzOption> BuildOptions(IEnumerable<TimeSpan> extra)
    {
        var minutes = new SortedSet<int>();
        for (var m = -720; m <= 840; m += 60) minutes.Add(m);
        foreach (var m in new[] { -570, -210, 210, 270, 330, 345, 390, 525, 570, 630, 765 }) minutes.Add(m);
        foreach (var e in extra) minutes.Add((int)e.TotalMinutes);

        var local = TimeZoneInfo.Local.GetUtcOffset(DateTime.Now);
        return minutes
            .Select(m =>
            {
                var offset = TimeSpan.FromMinutes(m);
                return new TzOption(offset, $"UTC{ExifTime.FormatOffset(offset)}" + (offset == local ? "  (this PC)" : ""));
            })
            .ToList();
    }

    public void Split(TzItemViewModel item)
    {
        if (Core.Split(item.Index)) Reconcile();
    }

    public void MoveToNext(TzItemViewModel item)
    {
        if (Core.MoveToNext(item.Index)) Reconcile();
    }

    public void DeleteBlock(TzBlockViewModel block)
    {
        if (Core.Delete(block.Core)) Reconcile();
    }

    public void OffsetsChanged() => RefreshState();

    private void Reconcile()
    {
        for (var k = 0; k < Core.Blocks.Count; k++)
        {
            var core = Core.Blocks[k];
            var vm = core.Tag as TzBlockViewModel ?? (TzBlockViewModel)(core.Tag = new TzBlockViewModel(this, core));
            if (k < Blocks.Count)
            {
                if (!ReferenceEquals(Blocks[k], vm))
                {
                    Blocks.Remove(vm);
                    Blocks.Insert(k, vm);
                }
            }
            else
            {
                Blocks.Add(vm);
            }

            vm.SyncItems(core.Items.Select(i => _items[i]).ToList());
        }

        while (Blocks.Count > Core.Blocks.Count) Blocks.RemoveAt(Blocks.Count - 1);
        RefreshState();
    }

    private void RefreshState()
    {
        for (var k = 0; k < Blocks.Count; k++)
        {
            Blocks[k].CanDelete = k > 0;
            Blocks[k].SetOption(Blocks[k].Core.Offset);
        }

        foreach (var i in _items) i.Refresh();
        ChangedCount = Core.Changed(i => _items[i].HasDate).Count();
        Summary = ChangedCount == 0 ? "No changes." : $"{ChangedCount} file(s) will be changed.";
    }

    public async Task<IReadOnlyList<string>> SaveAsync(CancellationToken ct = default)
    {
        var failures = new List<string>();
        if (_services.ExifTool.Service is not { } exif) return ["ExifTool is not available."];

        var changed = Core.Changed(i => _items[i].HasDate).ToList();
        IsSaving = true;
        Progress = 0;
        try
        {
            for (var n = 0; n < changed.Count; n++)
            {
                ct.ThrowIfCancellationRequested();
                var item = _items[changed[n]];
                try
                {
                    await exif.WriteOffsetAsync(item.Thumb.Entry.Path, Core.OffsetOf(item.Index), item.Info, item.IsVideo, ct);
                    _services.TimeInfos.Invalidate(item.Thumb.Entry.Path);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    failures.Add($"{item.Name}: {ex.Message}");
                }

                Progress = (n + 1) * 100.0 / changed.Count;
                Summary = $"Saving... {n + 1} / {changed.Count}";
            }
        }
        finally
        {
            IsSaving = false;
        }

        return failures;
    }

    public void Dispose()
    {
        foreach (var i in _items) i.Thumb.DetachView();
    }
}
