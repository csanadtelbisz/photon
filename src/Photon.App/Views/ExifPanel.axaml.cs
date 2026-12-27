using Avalonia.Controls;
using Photon.App.ViewModels;

namespace Photon.App.Views;

public partial class ExifPanel : UserControl
{
    public ExifPanel()
    {
        InitializeComponent();
    }

    private void OnToggleRow(object? sender, KeyValueRow row) => (DataContext as ExifPanelViewModel)?.ToggleShowAll();
    private void OnGpsRow(object? sender, (KeyValueRow Row, bool Control) args)
    {
        if (args.Row.IsGps) (DataContext as ExifPanelViewModel)?.ActivateGps(args.Control);
    }
}
