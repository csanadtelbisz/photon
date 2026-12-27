using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Photon.App.Services;
using Photon.Core.Imaging;
using Photon.Core.IO;
using Photon.Core.Metadata;

namespace Photon.App.ViewModels;

public sealed partial class ThumbnailItemViewModel : ViewModelBase
{
    private readonly ThumbnailService _thumbnails;
    private CancellationTokenSource? _cts;
    private ThumbnailLease? _lease;
    private int _views;

    [ObservableProperty] private Bitmap? _thumbnail;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _loadFailed;
    [ObservableProperty] private int? _width;
    [ObservableProperty] private int? _height;
    [ObservableProperty] private TimeSpan? _duration;
    [ObservableProperty] private TimeInfo? _time;
    [ObservableProperty] private bool _isDropTarget;
    [ObservableProperty] private bool _isTagged;

    public ThumbnailItemViewModel(FileEntry entry, ThumbnailService thumbnails, bool isFolder = false)
    {
        Entry = entry;
        IsFolder = isFolder;
        _thumbnails = thumbnails;
    }

    public FileEntry Entry { get; }
    public string Name => Entry.Name;
    public string? ContentHash { get; internal set; }
    public bool IsFolder { get; }
    public string FormatLabel => IsFolder ? "Folder" : ImageFormats.Label(Entry.Extension);
    public bool IsVideo => !IsFolder && ImageFormats.IsVideo(Entry.Extension);
    public bool ShowVideoPlaceholder => IsVideo && Thumbnail is null;
    public bool ShowVideoBadge => IsVideo && Thumbnail is not null;

    partial void OnThumbnailChanged(Bitmap? value)
    {
        OnPropertyChanged(nameof(ShowVideoPlaceholder));
        OnPropertyChanged(nameof(ShowVideoBadge));
    }

    public string Dimensions => Width is { } w && Height is { } h ? $"{w}x{h}" : "";

    public string Tooltip => IsFolder
        ? $"{Entry.Name}\nModified: {Entry.Modified.ToString("g", CultureInfo.CurrentCulture)}"
        :
        $"{Entry.Name}\n" +
        $"{DateLine}\n" +
        $"Dimensions: {(Width is { } w && Height is { } h ? $"{w} x {h}" : "unknown")}\n" +
        (IsVideo && Duration is { } d ? $"Duration: {VideoInfo.FormatTime(d)}\n" : "") +
        $"Size: {ByteSize.Format(Entry.Length)}";

    private string DateLine => Time?.Taken is { } taken
        ? $"Date taken: {taken.ToString("G", CultureInfo.CurrentCulture)}" +
          (Time.Offset is { } offset ? $" (UTC{ExifTime.FormatOffset(offset)})" : "")
        : $"Created: {Entry.Created.ToString("g", CultureInfo.CurrentCulture)} ({UtcOffsetText(Entry.Created)})";

    partial void OnTimeChanged(TimeInfo? value) => OnPropertyChanged(nameof(Tooltip));

    public async Task EnsureTimeAsync(TimeInfoService service)
    {
        if (IsFolder || Time is not null) return;
        Time = await service.GetAsync(Entry);
    }

    public static string UtcOffsetText(DateTime local)
    {
        var offset = TimeZoneInfo.Local.GetUtcOffset(local);
        return $"UTC{(offset < TimeSpan.Zero ? "-" : "+")}{offset:hh\\:mm}";
    }

    partial void OnDurationChanged(TimeSpan? value) => OnPropertyChanged(nameof(Tooltip));

    public async Task EnsureDurationAsync()
    {
        if (!IsVideo || Duration is not null) return;
        Duration = await VideoInfo.GetDurationAsync(Entry.Path);
    }

    partial void OnWidthChanged(int? value) => OnDimensionsChanged();

    partial void OnHeightChanged(int? value) => OnDimensionsChanged();

    private void OnDimensionsChanged()
    {
        OnPropertyChanged(nameof(Dimensions));
        OnPropertyChanged(nameof(Tooltip));
    }

    public void AttachView()
    {
        if (++_views == 1 && !IsFolder) _ = LoadAsync();
    }

    public void ReloadThumbnail()
    {
        if (_views == 0) return;
        _cts?.Cancel();
        Thumbnail = null;
        if (_lease is not null)
        {
            _thumbnails.Release(_lease);
            _lease = null;
        }

        _ = LoadAsync();
    }

    public void DetachView()
    {
        if (_views == 0 || --_views > 0) return;
        _cts?.Cancel();
        Thumbnail = null;
        if (_lease is not null)
        {
            _thumbnails.Release(_lease);
            _lease = null;
        }
    }

    private async Task LoadAsync()
    {
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        ThumbnailLease lease;
        try
        {
            lease = await _thumbnails.AcquireAsync(Entry, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch
        {
            LoadFailed = true;
            return;
        }

        if (cts.IsCancellationRequested || _views == 0)
        {
            _thumbnails.Release(lease);
            return;
        }

        if (_lease is not null) _thumbnails.Release(_lease);
        _lease = lease;
        Width ??= lease.Width;
        Height ??= lease.Height;
        LoadFailed = lease.Bitmap is null && !IsVideo;
        Thumbnail = lease.Bitmap;
        if (IsVideo) _ = EnsureDurationAsync();
    }
}
