using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Photon.App.Services;
using Photon.Core.IO;

namespace Photon.App.ViewModels;

public sealed class PreviewPanelViewModel : PanelViewModel
{
    public PreviewPanelViewModel(PreviewModel model)
        : base("preview", "Preview") => Model = model;

    public PreviewModel Model { get; }

    protected override void ActiveChanged(bool active)
    {
        if (active) Model.Refresh();
        else Model.StopVideo();
    }
}

public sealed class HistogramPanelViewModel : PanelViewModel
{
    public HistogramPanelViewModel(PreviewModel model)
        : base("histogram", "Histogram") => Model = model;

    public PreviewModel Model { get; }

    protected override void ActiveChanged(bool active)
    {
        if (active) Model.Refresh();
    }
}

public sealed class FoldersPanelViewModel : PanelViewModel
{
    public FoldersPanelViewModel()
        : base("folders", "Folders") => Tree = new FolderTreeViewModel();

    public FolderTreeViewModel Tree { get; }
}

public sealed partial class FolderRow : ViewModelBase
{
    public FolderRow(string path, string name, string location)
    {
        Path = path;
        Name = name;
        Location = location;
    }

    public string Path { get; }
    public string Name { get; }
    public string Location { get; }
    [ObservableProperty] private bool _isDropTarget;
}

public sealed partial class FavoritesPanelViewModel : PanelViewModel
{
    private readonly FavoritesService _favorites;

    [ObservableProperty] private FolderRow? _selectedFavorite;
    [ObservableProperty] private FolderRow? _selectedRecent;

    public FavoritesPanelViewModel(FavoritesService favorites)
        : base("favorites", "Favorites")
    {
        _favorites = favorites;
        favorites.Changed += (_, _) => Rebuild();
        Rebuild();
    }

    public ObservableCollection<FolderRow> Favorites { get; } = [];
    public ObservableCollection<FolderRow> Recent { get; } = [];

    public string? SelectedPath => (SelectedFavorite ?? SelectedRecent)?.Path;

    partial void OnSelectedFavoriteChanged(FolderRow? value)
    {
        if (value is not null) SelectedRecent = null;
    }

    partial void OnSelectedRecentChanged(FolderRow? value)
    {
        if (value is not null) SelectedFavorite = null;
    }

    public bool IsFavoritesEmpty => Favorites.Count == 0;

    private void Rebuild()
    {
        Fill(Favorites, _favorites.Favorites);
        Fill(Recent, _favorites.Recent.Where(r => !_favorites.IsFavorite(r)));
        OnPropertyChanged(nameof(IsFavoritesEmpty));
    }

    private static void Fill(ObservableCollection<FolderRow> target, IEnumerable<string> paths)
    {
        target.Clear();
        foreach (var p in paths)
            target.Add(new FolderRow(p, PathKey.DisplayName(p), Path.GetDirectoryName(p) ?? ""));
    }
}
