using CommunityToolkit.Mvvm.ComponentModel;
using Photon.App.Services;
using Photon.Core.Metadata;

namespace Photon.App.ViewModels;

public sealed partial class ExifPanelViewModel : CurrentFilePanelViewModel
{
    private readonly ExifToolHolder _exif;
    private readonly Func<IReadOnlyList<string>> _favorites;
    private readonly Func<string> _timestampFormat;
    private readonly Func<string> _gpsFormat;
    private readonly Action<string> _openMap;
    private IReadOnlyList<ExifTag> _tags = [];
    private bool _isVideo;

    [ObservableProperty] private IReadOnlyList<KeyValueRow> _rows = [];
    [ObservableProperty] private string? _message = "No file selected";
    [ObservableProperty] private string _filter = "";
    [ObservableProperty] private bool _showAll;

    public ExifPanelViewModel(ICurrentFileSource source, ExifToolHolder exif, Func<IReadOnlyList<string>> favorites,
        Func<string> timestampFormat, Func<string> gpsFormat, Action<string> openMap)
        : base("exif", "EXIF", source)
    {
        _exif = exif;
        _favorites = favorites;
        _timestampFormat = timestampFormat;
        _gpsFormat = gpsFormat;
        _openMap = openMap;
        exif.Changed += (_, _) => MarkDirty();
    }

    partial void OnFilterChanged(string value) => Rebuild();

    partial void OnShowAllChanged(bool value) => Rebuild();

    public void ToggleShowAll() => ShowAll = !ShowAll;

    public void RefreshFavorites() => Rebuild();

    public void ActivateGps(bool cycleFormat)
    {
        if (Current is not { } item) return;
        if (cycleFormat)
        {
            var formats = MetadataValueFormatter.GpsFormats;
            var index = Array.IndexOf(formats, _gpsFormat());
            var next = formats[(index + 1 + formats.Length) % formats.Length];
            _gpsFormatChanged?.Invoke(next);
        }
        else _openMap(item.Entry.Path);
    }

    private Action<string>? _gpsFormatChanged;
    public void SetGpsFormatChanged(Action<string> callback) => _gpsFormatChanged = callback;

    protected override async Task LoadAsync(ThumbnailItemViewModel? item, CancellationToken ct)
    {
        _tags = [];
        if (item is null)
        {
            Rows = [];
            Message = "No file selected";
            return;
        }

        if (_exif.Service is not { } service)
        {
            Rows = [];
            Message = "ExifTool was not found. Install it or set its path, then restart Photon.";
            return;
        }

        if (Rows.Count == 0) Message = "Loading...";
        var tags = await service.ReadAllAsync(item.Entry.Path, ct);
        _isVideo = item.IsVideo;
        _tags = tags;
        Message = _tags.Count == 0 ? "No metadata found." : null;
        Rebuild();
    }

    protected override void OnLoadFailed(Exception ex)
    {
        _tags = [];
        Rows = [];
        Message = "Could not read metadata: " + ex.Message;
    }

    private void Rebuild()
    {
        var filter = Filter.Trim();
        if (filter.Length > 0)
        {
            Rows = GroupedRows(_tags.Where(t => Matches(t, filter)));
            return;
        }

        var specs = _isVideo ? _favorites().Concat(ExifFavorites.VideoDefaults) : _favorites();
        var favorites = ExifFavorites.Resolve(specs, _tags, Format);
        if (favorites.Count == 0)
        {
            Rows = GroupedRows(_tags);
            return;
        }

        var rows = new List<KeyValueRow> { new("Favorites", "", IsHeader: true) };
        rows.AddRange(favorites.Select(f => new KeyValueRow(f.Label, f.Value, IsGps: f.Label.Equals("GPS", StringComparison.OrdinalIgnoreCase))));
        rows.Add(new KeyValueRow(ShowAll ? "Show less" : "Show all", "", IsToggle: true, IsExpanded: ShowAll));
        if (ShowAll) rows.AddRange(GroupedRows(_tags));
        Rows = rows;
    }

    private static bool Matches(ExifTag t, string filter) =>
        t.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || t.Value.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || t.Group.Contains(filter, StringComparison.OrdinalIgnoreCase);

    private List<KeyValueRow> GroupedRows(IEnumerable<ExifTag> tags)
    {
        var rows = new List<KeyValueRow>();
        foreach (var group in tags.GroupBy(t => t.Group))
        {
            rows.Add(new KeyValueRow(group.Key, "", IsHeader: true));
            rows.AddRange(group.Select(t => new KeyValueRow(t.Name, Format(t), IsGps: t.Name.Equals("GPSPosition", StringComparison.OrdinalIgnoreCase))));
        }

        return rows;
    }

    private string Format(ExifTag tag) => MetadataValueFormatter.FormatTag(tag, _timestampFormat(), _gpsFormat());
}
