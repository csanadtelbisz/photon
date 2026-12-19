using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Photon.App.Services;
using Photon.App.ViewModels;
using Photon.Core.IO;

namespace Photon.App.Views;

public partial class TimezoneEditorWindow : Window
{
    private readonly AppServices? _services;
    private readonly TimezoneEditorViewModel? _vm;
    private bool _saved;

    public TimezoneEditorWindow()
    {
        InitializeComponent();
    }

    public TimezoneEditorWindow(AppServices services, IReadOnlyList<FileEntry> entries)
        : this()
    {
        _services = services;
        _vm = new TimezoneEditorViewModel(services);
        DataContext = _vm;
        Opened += async (_, _) =>
        {
            try
            {
                await _vm.LoadAsync(entries);
            }
            catch (Exception ex)
            {
                await services.Dialogs.ShowErrorAsync("Time zone editor", ex.Message);
                Close();
            }
        };
        Closed += (_, _) => _vm.Dispose();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key != Key.Escape || _vm is not { IsSaving: false }) return;
        Close();
        e.Handled = true;
    }

    private void OnTilePrepared(object? sender, ItemsRepeaterElementPreparedEventArgs e)
    {
        if (e.Element.DataContext is TzItemViewModel item) item.Thumb.AttachView();
    }

    private void OnTileClearing(object? sender, ItemsRepeaterElementClearingEventArgs e)
    {
        if (e.Element.DataContext is TzItemViewModel item) item.Thumb.DetachView();
    }

    private void OnSplit(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is TzItemViewModel item) _vm?.Split(item);
    }

    private void OnMoveNext(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is TzItemViewModel item) _vm?.MoveToNext(item);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();

    private async void OnSave(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || _services is null || !_vm.CanSave) return;

        var count = _vm.ChangedCount;
        var message = $"{count} file(s) will be modified: the time zone offset is written into their metadata. Files without a change are left alone.";
        if (!await _services.Dialogs.ConfirmAsync("Save time zones", message)) return;

        var failures = await _vm.SaveAsync();
        _saved = failures.Count < count;
        if (failures.Count > 0)
        {
            var detail = string.Join("\n", failures.Take(10));
            if (failures.Count > 10) detail += $"\n... and {failures.Count - 10} more";
            await _services.Dialogs.ShowErrorAsync("Time zone editor", $"{failures.Count} file(s) could not be changed:\n{detail}");
        }

        Close();
    }

    public async Task<bool> ShowAsync(Window owner)
    {
        await ShowDialog(owner);
        return _saved;
    }
}
