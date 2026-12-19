using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Photon.Core.IO;

namespace Photon.App.ViewModels;

public sealed partial class FolderTreeViewModel : ViewModelBase
{
    [ObservableProperty] private FolderNodeViewModel? _selected;

    public FolderTreeViewModel()
    {
        foreach (var drive in DriveInfo.GetDrives())
        {
            var name = OperatingSystem.IsWindows() ? drive.Name.TrimEnd('\\') : drive.Name;
            Roots.Add(new FolderNodeViewModel(drive.RootDirectory.FullName, name, true, true, null));
        }
    }

    public ObservableCollection<FolderNodeViewModel> Roots { get; } = [];

    public async Task<FolderNodeViewModel?> RevealAsync(string path, bool select = true)
    {
        path = PathKey.Normalize(path);
        var root = Roots.FirstOrDefault(r => IsSameOrAncestor(r.Path, path));
        if (root is null) return null;

        var node = root;
        while (!PathKey.Equal(node.Path, path))
        {
            await node.EnsureChildrenAsync();
            node.IsExpanded = true;
            var next = node.Children.FirstOrDefault(c => !c.IsPlaceholder && IsSameOrAncestor(c.Path, path));
            if (next is null) return null;
            node = next;
        }

        if (select) Selected = node;
        return node;
    }

    public async Task<FolderNodeViewModel?> FindAsync(string path) => await RevealAsync(path, select: false);

    private static bool IsSameOrAncestor(string ancestor, string path)
    {
        var a = PathKey.Normalize(ancestor);
        if (PathKey.Comparer.Equals(a, path)) return true;
        var prefix = a.EndsWith(Path.DirectorySeparatorChar) ? a : a + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }
}
