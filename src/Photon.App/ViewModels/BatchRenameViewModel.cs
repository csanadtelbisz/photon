using CommunityToolkit.Mvvm.ComponentModel;
using Photon.Core.IO;
using Photon.Core.Tools;

namespace Photon.App.ViewModels;

public sealed partial class BatchRenameRow : ObservableObject
{
    [ObservableProperty] private string _originalName = "";
    [ObservableProperty] private string _newName = "";
    [ObservableProperty] private string? _error;

    public bool HasError => Error is not null;
    public string Tooltip => Error ?? NewName;

    partial void OnErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(Tooltip));
    }

    partial void OnNewNameChanged(string value) => OnPropertyChanged(nameof(Tooltip));
}

public sealed partial class BatchRenameViewModel : ViewModelBase
{
    private readonly IReadOnlyList<FileEntry> _files;
    private readonly IReadOnlyList<string> _folderNames; // sibling names not in the set, per file folder

    [ObservableProperty] private string _template = "";
    [ObservableProperty] private bool _canRename;
    [ObservableProperty] private int _changeCount;
    [ObservableProperty] private string _summary = "";

    public BatchRenameViewModel(IReadOnlyList<FileEntry> files, string template)
    {
        _files = files;
        _template = template;
        Rows = [.. files.Select(f => new BatchRenameRow { OriginalName = f.Name, NewName = f.Name })];

        // Existing sibling names in each folder that are NOT part of this set (collision source).
        var set = new HashSet<string>(files.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
        var siblings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in files.Select(f => System.IO.Path.GetDirectoryName(f.Path)!).Distinct())
        {
            try
            {
                foreach (var path in Directory.EnumerateFiles(folder))
                {
                    var name = System.IO.Path.GetFileName(path);
                    if (!set.Contains(name)) siblings.Add(name);
                }
            }
            catch
            {
            }
        }

        _folderNames = [.. siblings];
        Recompute();
    }

    public IReadOnlyList<BatchRenameRow> Rows { get; }

    partial void OnTemplateChanged(string value) => Recompute();

    private void Recompute()
    {
        var originals = _files.Select(f => f.Name).ToList();
        var plan = BatchRename.Plan(originals, Template, _folderNames);

        var changed = 0;
        var anyError = false;
        for (var i = 0; i < plan.Count; i++)
        {
            var result = plan[i];
            var row = Rows[i];
            row.NewName = result.NewName;
            row.Error = result.Error;
            if (result.HasError) anyError = true;
            if (result.Changed) changed++;
        }

        ChangeCount = changed;
        CanRename = !anyError && changed > 0;
        Summary = _files.Count == 1 ? "1 file" : $"{_files.Count} files";
    }

    /// <summary>Items (folder, old, new) for the names that actually change, in list order.</summary>
    public IReadOnlyList<BatchRename.ExecuteItem> BuildExecuteItems() =>
    [
        .. _files
            .Select((f, i) => (f, Rows[i]))
            .Where(x => !x.Item2.HasError && !string.Equals(x.f.Name, x.Item2.NewName, StringComparison.Ordinal))
            .Select(x => new BatchRename.ExecuteItem(System.IO.Path.GetDirectoryName(x.f.Path)!, x.f.Name, x.Item2.NewName))
    ];
}
