using Photon.App.Services;
using Photon.Core.IO;
using Photon.Core.Shell;

namespace Photon.App.ViewModels;

public sealed class FolderActions
{
    private readonly AppServices _services;

    public FolderActions(AppServices services) => _services = services;

    public event EventHandler<(string Old, string New)>? FolderRenamed;
    public event EventHandler<(string Parent, string Created)>? FolderCreated;

    public bool IsFavorite(string path) => _services.Favorites.IsFavorite(path);

    public void ToggleFavorite(string path) => _services.Favorites.Toggle(path);

    public void OpenInExplorer(string path)
    {
        try
        {
            ShellService.OpenFolder(path);
        }
        catch (Exception ex)
        {
            _ = _services.Dialogs.ShowErrorAsync("Open in file explorer", ex.Message);
        }
    }

    public async Task RenameAsync(string path)
    {
        var current = PathKey.DisplayName(path);
        var name = await _services.Dialogs.PromptAsync("Rename folder", "New folder name:", current);
        if (name is null) return;
        name = name.Trim();
        if (name.Length == 0 || name == current) return;

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            await _services.Dialogs.ShowErrorAsync("Rename folder", "The name contains characters that are not allowed.");
            return;
        }

        var parent = Path.GetDirectoryName(PathKey.Normalize(path));
        if (parent is null) return;
        var target = Path.Combine(parent, name);
        try
        {
            if (Directory.Exists(target) && !string.Equals(target, path, StringComparison.OrdinalIgnoreCase))
                throw new IOException("A folder with this name already exists.");
            Directory.Move(path, target);
        }
        catch (Exception ex)
        {
            await _services.Dialogs.ShowErrorAsync("Rename folder", ex.Message);
            return;
        }

        _services.Favorites.Rename(path, target);
        FolderRenamed?.Invoke(this, (path, target));
    }

    public async Task NewFolderAsync(string parent)
    {
        var name = await _services.Dialogs.PromptAsync("New folder", "Folder name:", "New folder");
        if (string.IsNullOrWhiteSpace(name)) return;
        name = name.Trim();

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            await _services.Dialogs.ShowErrorAsync("New folder", "The name contains characters that are not allowed.");
            return;
        }

        var target = Path.Combine(parent, name);
        try
        {
            if (Directory.Exists(target)) throw new IOException("A folder with this name already exists.");
            Directory.CreateDirectory(target);
        }
        catch (Exception ex)
        {
            await _services.Dialogs.ShowErrorAsync("New folder", ex.Message);
            return;
        }

        FolderCreated?.Invoke(this, (parent, target));
    }
}
