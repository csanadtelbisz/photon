using CommunityToolkit.Mvvm.ComponentModel;
using Photon.App.Services;
using Photon.Core.Metadata;

namespace Photon.App.ViewModels;

public sealed partial class ExifPanelViewModel : CurrentFilePanelViewModel
{
    private readonly ExifToolHolder _exif;
    private readonly Func<IReadOnlyList<string>> _favorites;
    private IReadOnlyList<ExifTag> _tags = [];
    private bool _isVideo;

    [ObservableProperty] private IReadOnlyList<KeyValueRow> _rows = [];
    [ObservableProperty] private string? _message = "No file selected";
    [ObservableProperty] private string _filter = "";
    [ObservableProperty] private bool _showAll;

    public ExifPanelViewModel(ICurrentFileSource source, ExifToolHolder exif, Func<IReadOnlyList<string>> favorites)
        : base("exif", "EXIF", source)
    {
        _exif = exif;
        _favorites = favorites;
        exif.Changed += (_, _) => MarkDirty();
    }

    partial void OnFilterChanged(string value) => Rebuild();

    partial void OnShowAllChanged(bool value) => Rebuild();

    public void ToggleShowAll() => ShowAll = !ShowAll;

    public void RefreshFavorites() => Rebuild();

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

        var specs = _isVideo
            ? _favorites().Select(s => s.StartsWith("Date taken=", StringComparison.Ordinal) ? "Date taken=CreationDate|" + s["Date taken=".Length..] : s)
                .Concat(ExifFavorites.VideoDefaults)
            : _favorites();
        var favorites = ExifFavorites.Resolve(specs, _tags);
        if (favorites.Count == 0)
        {
            Rows = GroupedRows(_tags);
            return;
        }

        var rows = new List<KeyValueRow> { new("Favorites", "", IsHeader: true) };
        rows.AddRange(favorites.Select(f => new KeyValueRow(f.Label, f.Value)));
        rows.Add(new KeyValueRow(ShowAll ? "Show less" : "Show all", "", IsToggle: true, IsExpanded: ShowAll));
        if (ShowAll) rows.AddRange(GroupedRows(_tags));
        Rows = rows;
    }

    private static bool Matches(ExifTag t, string filter) =>
        t.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || t.Value.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || t.Group.Contains(filter, StringComparison.OrdinalIgnoreCase);

    private static List<KeyValueRow> GroupedRows(IEnumerable<ExifTag> tags)
    {
        var rows = new List<KeyValueRow>();
        foreach (var group in tags.GroupBy(t => t.Group))
        {
            rows.Add(new KeyValueRow(group.Key, "", IsHeader: true));
            rows.AddRange(group.Select(t => new KeyValueRow(t.Name, t.Value)));
        }

        return rows;
    }
}
