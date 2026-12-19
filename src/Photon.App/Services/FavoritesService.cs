using System.Collections.ObjectModel;
using Photon.Core.IO;
using Photon.Core.Settings;

namespace Photon.App.Services;

public sealed class FavoritesService
{
    public const int MaxRecent = 20;
    private readonly SettingsStore _store;

    public FavoritesService(SettingsStore store)
    {
        _store = store;
        Favorites = new ObservableCollection<string>(store.Settings.Favorites);
        Recent = new ObservableCollection<string>(store.Settings.Recent.Take(MaxRecent));
    }

    public ObservableCollection<string> Favorites { get; }
    public ObservableCollection<string> Recent { get; }
    public event EventHandler? Changed;

    public bool IsFavorite(string path) => Favorites.Any(f => PathKey.Equal(f, path));

    public void Toggle(string path)
    {
        var existing = Favorites.FirstOrDefault(f => PathKey.Equal(f, path));
        if (existing is not null) Favorites.Remove(existing);
        else Favorites.Add(PathKey.Normalize(path));
        Persist();
    }

    public void AddRecent(string path)
    {
        path = PathKey.Normalize(path);
        var existing = Recent.FirstOrDefault(r => PathKey.Equal(r, path));
        if (existing is not null)
        {
            var idx = Recent.IndexOf(existing);
            if (idx == 0) return;
            Recent.Move(idx, 0);
        }
        else
        {
            Recent.Insert(0, path);
            while (Recent.Count > MaxRecent) Recent.RemoveAt(Recent.Count - 1);
        }

        Persist();
    }

    public void Rename(string oldPath, string newPath)
    {
        Remap(Favorites, oldPath, newPath);
        Remap(Recent, oldPath, newPath);
        Persist();
    }

    private static void Remap(ObservableCollection<string> list, string oldPath, string newPath)
    {
        for (var i = 0; i < list.Count; i++)
            list[i] = Reparent(list[i], oldPath, newPath);
    }

    public static string Reparent(string path, string oldPath, string newPath)
    {
        var p = PathKey.Normalize(path);
        var o = PathKey.Normalize(oldPath);
        if (PathKey.Comparer.Equals(p, o)) return PathKey.Normalize(newPath);
        var prefix = o.EndsWith(Path.DirectorySeparatorChar) ? o : o + Path.DirectorySeparatorChar;
        return p.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            ? Path.Combine(PathKey.Normalize(newPath), p[prefix.Length..])
            : path;
    }

    private void Persist()
    {
        _store.Settings.Favorites = [.. Favorites];
        _store.Settings.Recent = [.. Recent];
        _store.Save();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
