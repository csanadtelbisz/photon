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
    [ObservableProperty] private VideoPlayerViewModel? _video;

    public PhotoDiffSideViewModel(AppServices services)
    {
        _services = services;
        Thumbnails = new ThumbnailListViewModel(services);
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

    private readonly AppServices _services;

    public ThumbnailListViewModel Thumbnails { get; }
    public bool HasPhoto => Photo is not null;
    public bool IsVideo => Photo is not null && ImageFormats.IsVideo(Photo.Extension);
    public bool ShowImage => HasPhoto && !IsVideo;
    public bool ShowVideo => HasPhoto && IsVideo;
    public string EmptyMessage => Message ?? "Choose a photo from the thumbnails below.";

    public async Task InitializeAsync(string? path)
    {
        if (path is not null && File.Exists(path) && ImageFormats.IsSupported(Path.GetExtension(path)))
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
            Video?.Dispose();
            Video = null;
            Photo = null;
            Message = null;
            PathText = Path.GetFullPath(path);
            if (!PathKey.Equal(Thumbnails.Path, PathText)) await Thumbnails.LoadAsync(PathText);
            Thumbnails.DeselectAll();
            OnPropertyChanged(nameof(HasPhoto));
            OnPropertyChanged(nameof(EmptyMessage));
            return;
        }
        if (File.Exists(path) && ImageFormats.IsSupported(Path.GetExtension(path)))
        {
            var info = new FileInfo(path);
            if (!PathKey.Equal(Thumbnails.Path, info.DirectoryName)) await Thumbnails.LoadAsync(info.DirectoryName!);
            await SetPhotoAsync(new FileEntry(info.FullName, info.Name, info.Extension, info.Length,
                info.CreationTime, info.LastWriteTime));
            return;
        }
        Photo = null;
        Video?.Dispose();
        Video = null;
        PathText = text;
        Message = "Invalid path. Enter a supported photo file or an existing folder.";
        OnPropertyChanged(nameof(HasPhoto));
        OnPropertyChanged(nameof(EmptyMessage));
    }

    public async Task SetPhotoAsync(FileEntry entry)
    {
        var folder = Path.GetDirectoryName(entry.Path);
        if (folder is not null && !PathKey.Equal(Thumbnails.Path, folder)) await Thumbnails.LoadAsync(folder);
        Video?.Dispose();
        Video = ImageFormats.IsVideo(entry.Extension) ? new VideoPlayerViewModel(_services, entry.Path) : null;
        Photo = entry;
        PathText = entry.Path;
        Message = null;
        OnPropertyChanged(nameof(HasPhoto));
        OnPropertyChanged(nameof(IsVideo));
        OnPropertyChanged(nameof(ShowImage));
        OnPropertyChanged(nameof(ShowVideo));
        OnPropertyChanged(nameof(EmptyMessage));
    }

    public async Task RemovePhotoAsync()
    {
        var folder = Photo is { } photo ? Path.GetDirectoryName(photo.Path) : Thumbnails.Path;
        Video?.Dispose();
        Video = null;
        Photo = null;
        Message = null;
        if (folder is not null && Directory.Exists(folder))
        {
            PathText = folder;
            if (!PathKey.Equal(Thumbnails.Path, folder)) await Thumbnails.LoadAsync(folder);
        }
        Thumbnails.DeselectAll();
        OnPropertyChanged(nameof(HasPhoto));
        OnPropertyChanged(nameof(IsVideo));
        OnPropertyChanged(nameof(ShowImage));
        OnPropertyChanged(nameof(ShowVideo));
        OnPropertyChanged(nameof(EmptyMessage));
    }
}
