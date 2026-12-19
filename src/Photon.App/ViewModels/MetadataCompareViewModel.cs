using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Photon.Core.Metadata;

namespace Photon.App.ViewModels;

public sealed class MetadataDiffRow
{
    public MetadataDiffRow(MetadataDiffEntry entry)
    {
        Name = entry.Name;
        Group = entry.Group;
        LeftText = entry.Left ?? "(missing)";
        RightText = entry.Right ?? "(missing)";
        LeftMissing = entry.Left is null;
        RightMissing = entry.Right is null;
    }

    public string Name { get; }
    public string Group { get; }
    public string LeftText { get; }
    public string RightText { get; }
    public bool LeftMissing { get; }
    public bool RightMissing { get; }
}

public sealed partial class MetadataCompareViewModel : ViewModelBase
{
    [ObservableProperty] private string _status = "Reading metadata...";

    public MetadataCompareViewModel(string leftName, string rightName)
    {
        LeftName = leftName;
        RightName = rightName;
    }

    public string LeftName { get; }
    public string RightName { get; }
    public ObservableCollection<MetadataDiffRow> Rows { get; } = new();

    public async Task LoadAsync(ExifToolService exif, string leftPath, string rightPath)
    {
        try
        {
            var left = await exif.ReadAllAsync(leftPath);
            var right = await exif.ReadAllAsync(rightPath);
            var diff = await Task.Run(() => MetadataDiff.Compare(left, right));
            foreach (var d in diff) Rows.Add(new MetadataDiffRow(d));
            Status = diff.Count == 0 ? "No metadata differences." : $"{diff.Count} differing entries.";
        }
        catch (Exception ex)
        {
            Status = "Could not read metadata: " + ex.Message;
        }
    }
}
