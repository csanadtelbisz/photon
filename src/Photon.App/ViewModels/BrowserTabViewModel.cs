using CommunityToolkit.Mvvm.ComponentModel;
using Photon.App.Services;
using Photon.Core.IO;

namespace Photon.App.ViewModels;

public static class SortLabels
{
    public static string For(SortField field) => field switch
    {
        SortField.Name => "File name",
        SortField.DateTaken => "Date taken",
        SortField.Modified => "Last modified",
        SortField.Custom => "Custom",
        _ => "Size",
    };
}

public sealed partial class BrowserTabViewModel : TabItemViewModel, ICurrentFileSource
{
    private readonly AppServices _services;

    [ObservableProperty] private string _path = "";
    [ObservableProperty] private string _pathText = "";
    [ObservableProperty] private bool _isFavorite;

    public BrowserTabViewModel(AppServices services)
    {
        _services = services;
        List = new ThumbnailListViewModel(services);
        List.FolderActivated += (_, folder) => _ = NavigateAsync(folder);
        List.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(ThumbnailListViewModel.CurrentItem):
                    OnPropertyChanged(nameof(CurrentItem));
                    OnPropertyChanged(nameof(CurrentText));
                    break;
                case nameof(ThumbnailListViewModel.Items):
                    OnPropertyChanged(nameof(DirectoryText));
                    OnPropertyChanged(nameof(CurrentText));
                    break;
                case nameof(ThumbnailListViewModel.SelectedCount):
                case nameof(ThumbnailListViewModel.SelectedBytes):
                    OnPropertyChanged(nameof(SelectionText));
                    OnPropertyChanged(nameof(CurrentText));
                    break;
                case nameof(ThumbnailListViewModel.SortField):
                    OnPropertyChanged(nameof(SortLabel));
                    break;
                case nameof(ThumbnailListViewModel.TotalBytes):
                    OnPropertyChanged(nameof(DirectoryText));
                    break;
            }
        };
        services.Favorites.Changed += (_, _) => IsFavorite = Path.Length > 0 && services.Favorites.IsFavorite(Path);
    }

    public ThumbnailListViewModel List { get; }
    public ThumbnailItemViewModel? CurrentItem => List.CurrentItem;

    public string CurrentText => List.CurrentItem is { } c && List.CurrentIndex >= 0
        ? $"{c.Name}  [{List.CurrentIndex + 1}/{List.TotalCount}]"
        : "";

    public string SortLabel => SortLabels.For(List.SortField);

    public string DirectoryText => $"{List.TotalCount} files ({ByteSize.Format(List.TotalBytes)})";

    public string SelectionText => $"{List.SelectedCount} selected ({ByteSize.Format(List.SelectedBytes)})";

    public event EventHandler? Navigated;

    public async Task NavigateAsync(string path, bool startBackgroundWork = true)
    {
        path = PathKey.Normalize(path);
        Path = path;
        PathText = path;
        Title = PathKey.DisplayName(path);
        Tooltip = path;
        IsFavorite = _services.Favorites.IsFavorite(path);
        _services.Favorites.AddRecent(path);
        await List.LoadAsync(path, startBackgroundWork: startBackgroundWork);
        Navigated?.Invoke(this, EventArgs.Empty);
    }

    public async Task CommitPathTextAsync()
    {
        var text = PathText.Trim().Trim('"');
        if (text.Length > 0 && Directory.Exists(text))
        {
            await NavigateAsync(text);
            return;
        }

        PathText = Path;
        await _services.Dialogs.ShowErrorAsync("Path not found", $"The specified path does not exist:\n{text}");
    }

    public Task RefreshAsync() => List.RefreshAsync();

    public void ToggleFavorite()
    {
        if (Path.Length > 0) _services.Favorites.Toggle(Path);
    }

    public Task GoUpAsync() =>
        System.IO.Path.GetDirectoryName(Path) is { } parent ? NavigateAsync(parent) : Task.CompletedTask;

    public void SetSortField(SortField field) => List.SetSort(field, List.SortAscending);

    public void ToggleSortDirection() => List.SetSort(List.SortField, !List.SortAscending);

    public async Task RenameCurrentFileAsync()
    {
        if (List.CurrentItem is not { } item) return;
        var name = await _services.Dialogs.PromptAsync("Rename file", "New file name:", item.Name, selectStemOnly: true);
        if (name is null) return;
        name = name.Trim();
        if (name.Length == 0 || name == item.Name) return;

        if (name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
        {
            await _services.Dialogs.ShowErrorAsync("Rename file", "The name contains characters that are not allowed.");
            return;
        }

        var target = System.IO.Path.Combine(Path, name);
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

        await List.RefreshAsync();
        List.SelectByPath(target);
    }
}
