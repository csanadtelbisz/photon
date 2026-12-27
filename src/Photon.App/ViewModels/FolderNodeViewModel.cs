using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Photon.Core.IO;

namespace Photon.App.ViewModels;

public sealed partial class FolderNodeViewModel : ViewModelBase
{
    private bool _loaded;
    private Task? _loading;

    [ObservableProperty] private bool _isExpanded;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _isDropTarget;

    public FolderNodeViewModel(string path, string name, bool isDrive, bool hasChildren, FolderNodeViewModel? parent)
    {
        Path = path;
        Name = name;
        IsDrive = isDrive;
        Parent = parent;
        if (hasChildren) Children.Add(Placeholder());
    }

    public string Path { get; }
    public string Name { get; }
    public bool IsDrive { get; }
    public bool IsPlaceholder { get; private init; }
    public FolderNodeViewModel? Parent { get; }
    public ObservableCollection<FolderNodeViewModel> Children { get; } = [];

    private static FolderNodeViewModel Placeholder() =>
        new("", "Loading...", false, false, null) { IsPlaceholder = true };

    partial void OnIsExpandedChanged(bool value)
    {
        if (value) _ = EnsureChildrenAsync();
    }

    public Task EnsureChildrenAsync() => _loaded ? Task.CompletedTask : _loading ??= LoadChildrenAsync();

    public async Task ReloadChildrenAsync()
    {
        if (_loading is not null) await _loading;
        _loaded = false;
        _loading = null;
        await EnsureChildrenAsync();
    }

    private async Task LoadChildrenAsync()
    {
        var path = Path;
        var found = await Task.Run(() =>
            DirectoryScanner.GetSubdirectories(path)
                .Select(d => (d, DirectoryScanner.HasSubdirectories(d)))
                .ToList());

        var expandedPaths = Children.Where(c => c.IsExpanded).Select(c => c.Path).ToHashSet(PathKey.Comparer);
        Children.Clear();
        foreach (var (dir, has) in found)
        {
            var node = new FolderNodeViewModel(dir, PathKey.DisplayName(dir), false, has, this);
            Children.Add(node);
            if (expandedPaths.Contains(dir)) node.IsExpanded = true;
        }

        _loaded = true;
    }
}

