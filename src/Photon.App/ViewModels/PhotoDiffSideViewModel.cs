using CommunityToolkit.Mvvm.ComponentModel;
using Photon.App.Services;
using Photon.Core.Imaging;
using Photon.Core.IO;

namespace Photon.App.ViewModels;

public sealed partial class PhotoDiffSideViewModel : ViewModelBase
{
    [ObservableProperty] private string _pathText = "";
    [ObservableProperty] private FileEntry? _photo;
    [ObservableProperty] private string? _message;

    public PhotoDiffSideViewModel(AppServices services)
    {
        Thumbnails = new ThumbnailListViewModel(services, imagesOnly: true);
        Thumbnails.FolderActivated += (_, folder) => _ = OpenPathAsync(folder);
        Thumbnails.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ThumbnailListViewModel.CurrentItem)
                && Thumbnails.CurrentItem is { IsFolder: false } item)
                _ = SetPhotoAsync(item.Entry);
        };
        Thumbnails.ItemActivated += (_, item) =>
        {
            if (!item.IsFolder) _ = SetPhotoAsync(item.Entry);
        };
    }

    public ThumbnailListViewModel Thumbnails { get; }
    public bool HasPhoto => Photo is not null;
    public string EmptyMessage => Message ?? "Choose a photo from the thumbnails below.";

    public async Task InitializeAsync(string? path)
    {
        if (path is not null && File.Exists(path) && ImageFormats.IsSupported(Path.GetExtension(path))
            && !ImageFormats.IsVideo(Path.GetExtension(path)))
        {
            var file = new FileInfo(path);
            await OpenPathAsync(file.FullName);
            return;
        }
        var folder = path is not null && Directory.Exists(path) ? path
            : path is not null ? Path.GetDirectoryName(path) : null;
        if (folder is null || !Directory.Exists(folder)) folder = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) folder = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        await OpenPathAsync(folder);
    }

    public async Task OpenPathAsync(string text)
    {
        var path = text.Trim().Trim('"');
        if (Directory.Exists(path))
        {
            Photo = null;
            Message = null;
            PathText = Path.GetFullPath(path);
            if (!PathKey.Equal(Thumbnails.Path, PathText)) await Thumbnails.LoadAsync(PathText);
            Thumbnails.DeselectAll();
            OnPropertyChanged(nameof(HasPhoto));
            OnPropertyChanged(nameof(EmptyMessage));
            return;
        }
        if (File.Exists(path) && ImageFormats.IsSupported(Path.GetExtension(path)) && !ImageFormats.IsVideo(Path.GetExtension(path)))
        {
            var info = new FileInfo(path);
            if (!PathKey.Equal(Thumbnails.Path, info.DirectoryName)) await Thumbnails.LoadAsync(info.DirectoryName!);
            await SetPhotoAsync(new FileEntry(info.FullName, info.Name, info.Extension, info.Length,
                info.CreationTime, info.LastWriteTime));
            return;
        }
        Photo = null;
        PathText = text;
        Message = "Invalid path. Enter a supported photo file or an existing folder.";
        OnPropertyChanged(nameof(HasPhoto));
        OnPropertyChanged(nameof(EmptyMessage));
    }

    public async Task SetPhotoAsync(FileEntry entry)
    {
        if (ImageFormats.IsVideo(entry.Extension)) return;
        var folder = Path.GetDirectoryName(entry.Path);
        if (folder is not null && !PathKey.Equal(Thumbnails.Path, folder)) await Thumbnails.LoadAsync(folder);
        Photo = entry;
        PathText = entry.Path;
        Message = null;
        OnPropertyChanged(nameof(HasPhoto));
        OnPropertyChanged(nameof(EmptyMessage));
    }

    public async Task RemovePhotoAsync()
    {
        var folder = Photo is { } photo ? Path.GetDirectoryName(photo.Path) : Thumbnails.Path;
        Photo = null;
        Message = null;
        if (folder is not null && Directory.Exists(folder))
        {
            PathText = folder;
            if (!PathKey.Equal(Thumbnails.Path, folder)) await Thumbnails.LoadAsync(folder);
        }
        Thumbnails.DeselectAll();
        OnPropertyChanged(nameof(HasPhoto));
        OnPropertyChanged(nameof(EmptyMessage));
    }
}
