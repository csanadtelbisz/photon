using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Photon.App.Services;
using Photon.App.ViewModels;

namespace Photon.App.Views;

public partial class CompressionWindow : Window
{
    private readonly AppServices? _services;
    private readonly CompressionViewModel? _vm;

    public CompressionWindow() => InitializeComponent();

    public CompressionWindow(AppServices services, IReadOnlyList<Photon.Core.IO.FileEntry> entries)
    {
        InitializeComponent();
        _services = services;
        _vm = new CompressionViewModel(services, entries);
        DataContext = _vm;
        Closed += (_, _) => _vm?.Dispose();
    }

    protected override async void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key != Key.Escape) return;
        _vm?.Cancel();
        if (_vm is not null) await _vm.WaitForCompletionAsync();
        Close();
        e.Handled = true;
    }

    private async void OnCompress(object? sender, RoutedEventArgs e)
    {
        if (_services is null || _vm is null) return;
        var ffmpeg = _services.Settings.FfmpegPath;
        if (!string.IsNullOrWhiteSpace(ffmpeg) ? !File.Exists(ffmpeg) : !IsOnPath("ffmpeg.exe"))
        {
            await _services.Dialogs.ShowErrorAsync("Compression", "FFmpeg was not found. Install FFmpeg or set its executable path in Preferences → Video → FFmpeg path.");
            return;
        }
        if (_services.Settings.ExifToolPath is { Length: > 0 } path && !File.Exists(path))
        {
            await _services.Dialogs.ShowErrorAsync("Compression", "The configured ExifTool path does not exist.");
            return;
        }
        await _vm.RunAsync();
    }

    private async void OnFinalize(object? sender, RoutedEventArgs e)
    {
        if (_services is null || _vm is null || !_vm.CanFinalize) return;
        var options = await new CompressionFinalizeWindow(_vm.Rows.ToList()).ShowAsync(this);
        if (options is null) return;
        try
        {
            _vm.FinalizeOutputs(options.AppendSuffix, options.Suffix, options.KeepOriginal);
            Close();
        }
        catch (Exception ex)
        {
            await _services.Dialogs.ShowErrorAsync("Finalize compression", ex.Message);
        }
    }

    private async void OnCancel(object? sender, RoutedEventArgs e)
    {
        _vm?.Cancel();
        if (_vm is not null) await _vm.WaitForCompletionAsync();
        Close();
    }

    private void OnChooseSource(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || (sender as Control)?.DataContext is not CompressionRowViewModel row) return;
        row.UseCompressed = false;
        if (e.ClickCount >= 2) OpenFullScreen(row.Entry);
        e.Handled = true;
    }

    private void OnChooseOutput(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || (sender as Control)?.DataContext is not CompressionRowViewModel { OutputThumb: { } thumb } row) return;
        row.UseCompressed = true;
        if (e.ClickCount >= 2) OpenFullScreen(thumb.Entry);
        e.Handled = true;
    }

    private void OnDiff(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not CompressionRowViewModel { OutputThumb: { } thumb } row) return;
        if (_services is not null) new ImageCompareWindow(_services, row.Entry, thumb.Entry, Path.GetDirectoryName(row.Entry.Path)).Show(this);
    }

    private void OpenFullScreen(Photon.Core.IO.FileEntry entry)
    {
        if (_services is null) return;
        var list = new ThumbnailListViewModel(_services);
        list.LoadEntries([entry]);
        list.SelectOnly(list.Items[0]);
        new FullScreenWindow(new FullScreenViewModel(_services, list), _services, this).Show();
    }

    private static bool IsOnPath(string executable)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        return path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(directory => File.Exists(Path.Combine(directory.Trim('"'), executable)));
    }
}
