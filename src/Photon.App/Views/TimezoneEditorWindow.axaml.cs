using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Photon.App.Services;
using Photon.App.ViewModels;
using Photon.Core.IO;

namespace Photon.App.Views;

public partial class TimezoneEditorWindow : Window
{
    private readonly AppServices? _services;
    private readonly TimezoneEditorViewModel? _vm;
    private bool _saved;
    public event Action<FileEntry>? OpenFileRequested;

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

    private void OnMoveFirstBlockNext(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is TzItemViewModel item) _vm?.MoveFirstBlockToNext(item);
    }

    private void OnAdjustAll(object? sender, RoutedEventArgs e) => _vm?.SetAdjustDatesForEdited(true);

    private void OnDoNotAdjustAll(object? sender, RoutedEventArgs e) => _vm?.SetAdjustDatesForEdited(false);

    private void OnToggleDateAdjust(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && (sender as Control)?.DataContext is TzItemViewModel item)
        {
            item.AdjustDates = !item.AdjustDates;
            e.Handled = true;
        }
    }

    private void OnTilePressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.ClickCount == 2
            && (e.Source as Avalonia.Visual)?.FindAncestorOfType<Button>(true) is null
            && (sender as Control)?.DataContext is TzItemViewModel item)
        {
            OpenFileRequested?.Invoke(item.Thumb.Entry);
        }
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();

    private async void OnSave(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || _services is null || !_vm.CanSave) return;

        IReadOnlyList<TzSaveItemViewModel> items;
        try
        {
            items = await _vm.PrepareSaveAsync();
        }
        catch (Exception ex)
        {
            await _services.Dialogs.ShowErrorAsync("Time zone editor", ex.Message);
            return;
        }

        if (items.Count == 0 || !await new TimezoneSaveWindow(items).ShowAsync(this)) return;

        var failures = await _vm.SaveAsync(items);
        _saved = failures.Count < items.Count;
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
