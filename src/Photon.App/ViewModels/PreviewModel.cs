using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Photon.App.Services;
using Photon.Core.Imaging;

namespace Photon.App.ViewModels;

public sealed partial class PreviewModel : ViewModelBase
{
    private const int PreviewSize = 1280;

    private readonly AppServices _services;
    private readonly ICurrentFileSource _source;
    private CancellationTokenSource? _cts;
    private bool _dirty = true;

    [ObservableProperty] private Bitmap? _image;
    [ObservableProperty] private VideoPlayerViewModel? _video;
    [ObservableProperty] private Histogram? _histogram;
    [ObservableProperty] private string? _message = "No file selected";

    public PreviewModel(AppServices services, ICurrentFileSource source)
    {
        _services = services;
        _source = source;
        source.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(ICurrentFileSource.CurrentItem)) return;
            _dirty = true;
            Refresh();
        };
    }

    public Func<bool> IsNeeded { get; set; } = () => true;
    public Func<bool> VideoAllowed { get; set; } = () => false;

    public void Refresh()
    {
        if (!_dirty || !IsNeeded()) return;
        _dirty = false;
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        _ = LoadAsync(_source.CurrentItem, cts.Token);
    }

    /// <summary>Loads the current file again, for example after the full screen viewer closed.</summary>
    public void Invalidate()
    {
        _dirty = true;
        Refresh();
    }

    public void StopVideo()
    {
        if (Video is null) return;
        _cts?.Cancel();
        SetVideo(null);
        _dirty = true;
    }

    private async Task LoadAsync(ThumbnailItemViewModel? item, CancellationToken ct)
    {
        try
        {
            SetVideo(null);
            if (item is null)
            {
                Replace(null, null, "No file selected");
                return;
            }

            if (item.IsVideo)
            {
                if (!VideoAllowed())
                {
                    Replace(null, null, "No histogram for video files.");
                    return;
                }

                Replace(null, null, null);
                await Task.Delay(250, ct);
                SetVideo(new VideoPlayerViewModel(_services, item.Entry.Path));
                return;
            }

            await Task.Delay(100, ct);
            var path = item.Entry.Path;
            var (bitmap, histogram) = await Task.Run(() =>
            {
                var raw = ImageDecoder.Decode(path, PreviewSize);
                return (BitmapFactory.Create(raw), Histogram.Compute(raw));
            }, ct);

            if (ct.IsCancellationRequested)
            {
                bitmap.Dispose();
                return;
            }

            Replace(bitmap, histogram, null);
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
            if (!ct.IsCancellationRequested) Replace(null, null, "This file cannot be displayed.");
        }
    }

    private void SetVideo(VideoPlayerViewModel? video)
    {
        var old = Video;
        Video = video;
        old?.Dispose();
    }

    private void Replace(Bitmap? image, Histogram? histogram, string? message)
    {
        var old = Image;
        Image = image;
        Histogram = histogram;
        Message = message;
        if (old is not null) Dispatcher.UIThread.Post(old.Dispose, DispatcherPriority.Background);
    }
}
