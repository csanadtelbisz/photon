using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Photon.App.Services;
using Photon.Core.Imaging;

namespace Photon.App.ViewModels;

public sealed partial class InfoPanelViewModel : CurrentFilePanelViewModel
{
    private ThumbnailItemViewModel? _watched;

    [ObservableProperty] private IReadOnlyList<KeyValueRow> _rows = [];
    [ObservableProperty] private string? _message = "No file selected";

    public InfoPanelViewModel(ICurrentFileSource source)
        : base("info", "Info", source)
    {
    }

    protected override int DebounceMs => 40;

    protected override async Task LoadAsync(ThumbnailItemViewModel? item, CancellationToken ct)
    {
        if (_watched is not null) _watched.PropertyChanged -= OnItemChanged;
        _watched = item;
        if (item is null)
        {
            Rows = [];
            Message = "No file selected";
            return;
        }

        item.PropertyChanged += OnItemChanged;
        if (item.IsVideo) _ = item.EnsureDurationAsync();
        Message = null;
        Rows = Build(item);

        if (item.Width is null && !item.IsVideo)
        {
            var size = await Task.Run(() => ImageDecoder.ReadSize(item.Entry.Path), ct);
            if (size is { } s && item.Width is null)
            {
                item.Width = s.Width;
                item.Height = s.Height;
            }
        }
    }

    protected override void OnLoadFailed(Exception ex) => Message = ex.Message;

    private void OnItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ThumbnailItemViewModel.Dimensions) or nameof(ThumbnailItemViewModel.Duration)
            && sender is ThumbnailItemViewModel item && ReferenceEquals(item, Current))
            Rows = Build(item);
    }

    private static IReadOnlyList<KeyValueRow> Build(ThumbnailItemViewModel item)
    {
        var e = item.Entry;
        var rows = new List<KeyValueRow>
        {
            new("Name", e.Name),
            new("Type", item.FormatLabel + (item.IsVideo ? " video" : " image")),
            new("Folder", Path.GetDirectoryName(e.Path) ?? ""),
            new("Size", $"{ByteSize.Format(e.Length)} ({e.Length.ToString("N0", CultureInfo.CurrentCulture)} bytes)"),
        };

        if (item.Width is { } w && item.Height is { } h)
        {
            rows.Add(new("Dimensions", $"{w} x {h}"));
            rows.Add(new("Megapixels", (w * (double)h / 1_000_000).ToString("0.0", CultureInfo.CurrentCulture) + " MP"));
        }

        if (item.IsVideo && item.Duration is { } duration) rows.Add(new("Duration", VideoInfo.FormatTime(duration)));
        rows.Add(new("Created", $"{e.Created.ToString("G", CultureInfo.CurrentCulture)} ({ThumbnailItemViewModel.UtcOffsetText(e.Created)})"));
        rows.Add(new("Modified", e.Modified.ToString("G", CultureInfo.CurrentCulture)));
        try
        {
            rows.Add(new("Attributes", File.GetAttributes(e.Path).ToString()));
        }
        catch
        {
        }

        return rows;
    }
}
