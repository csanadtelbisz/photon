using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Photon.App.ViewModels;

namespace Photon.App.Views;

public partial class TimezoneSaveWindow : Window
{
    private bool _save;

    public TimezoneSaveWindow() => InitializeComponent();

    public TimezoneSaveWindow(IReadOnlyList<TzSaveItemViewModel> items) : this()
    {
        DataContext = items;
    }

    private void OnInfo(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && sender is Control control)
            ToolTip.SetIsOpen(control, true);
    }

    private void OnSave(object? sender, RoutedEventArgs e)
    {
        _save = true;
        Close();
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();

    public async Task<bool> ShowAsync(Window owner)
    {
        await ShowDialog(owner);
        return _save;
    }
}
