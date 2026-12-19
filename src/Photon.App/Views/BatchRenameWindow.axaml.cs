using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Photon.App.Services;
using Photon.App.ViewModels;
using Photon.Core.IO;
using Photon.Core.Tools;

namespace Photon.App.Views;

public partial class BatchRenameWindow : Window
{
    private readonly AppServices? _services;
    private readonly BatchRenameViewModel? _vm;
    private bool _renamedAny;

    public BatchRenameWindow()
    {
        InitializeComponent();
    }

    public BatchRenameWindow(AppServices services, IReadOnlyList<FileEntry> files)
        : this()
    {
        _services = services;
        _vm = new BatchRenameViewModel(files, services.Settings.BatchRenameTemplate);
        DataContext = _vm;

        // Enter in the template box must not trigger Rename (handle it here, do nothing).
        TemplateBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) e.Handled = true;
        };
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();

    private async void OnRename(object? sender, RoutedEventArgs e)
    {
        if (_vm is null || _services is null || !_vm.CanRename) return;

        var items = _vm.BuildExecuteItems();
        if (items.Count == 0) return;

        if (!await _services.Dialogs.ConfirmAsync("Batch rename", $"Do you want to rename {items.Count} files?"))
            return;

        var failures = BatchRename.Execute(items);
        _renamedAny = items.Count > failures.Count;

        _services.Settings.BatchRenameTemplate = _vm.Template;
        _services.Store.Save();

        if (failures.Count > 0)
        {
            var detail = string.Join("\n", failures.Take(10).Select(f => $"{f.Item.OldName}: {f.Error}"));
            if (failures.Count > 10) detail += $"\n... and {failures.Count - 10} more";
            await _services.Dialogs.ShowErrorAsync("Batch rename", $"{failures.Count} file(s) could not be renamed:\n{detail}");
        }

        Close();
    }

    public async Task<bool> ShowAsync(Window owner)
    {
        await ShowDialog(owner);
        return _renamedAny;
    }
}
