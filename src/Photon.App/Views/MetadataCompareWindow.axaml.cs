using Avalonia.Controls;
using Photon.App.ViewModels;
using Photon.Core.IO;
using Photon.Core.Metadata;

namespace Photon.App.Views;

public partial class MetadataCompareWindow : Window
{
    public MetadataCompareWindow()
    {
        InitializeComponent();
    }

    public MetadataCompareWindow(ExifToolService exif, FileEntry left, FileEntry right)
        : this()
    {
        var vm = new MetadataCompareViewModel(left.Name, right.Name);
        DataContext = vm;
        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Escape) Close();
        };
        Opened += async (_, _) => await vm.LoadAsync(exif, left.Path, right.Path);
    }
}
