using Avalonia.Controls;
using Avalonia.Interactivity;
using Photon.App.ViewModels;

namespace Photon.App.Views;

public sealed record CompressionFinalizeOptions(bool AppendSuffix, string Suffix, bool KeepOriginal);

public partial class CompressionFinalizeWindow : Window
{
    private readonly IReadOnlyList<CompressionRowViewModel> _rows;

    public CompressionFinalizeWindow() : this([]) { }

    public CompressionFinalizeWindow(IReadOnlyList<CompressionRowViewModel> rows)
    {
        InitializeComponent();
        _rows = rows;
        SuffixBox.IsEnabled = true;
        ReadyCountText.Text = $"{rows.Count(row => row.OutputThumb is not null && row.UseCompressed)} compressed file(s) are selected to finalize.";
    }

    public Task<CompressionFinalizeOptions?> ShowAsync(Window owner) => ShowDialog<CompressionFinalizeOptions?>(owner);

    private void OnSuffixChanged(object? sender, RoutedEventArgs e) => SuffixBox.IsEnabled = SuffixCheckBox.IsChecked == true;

    private void OnFinalize(object? sender, RoutedEventArgs e)
    {
        var append = SuffixCheckBox.IsChecked == true;
        var suffix = SuffixBox.Text ?? "";
        var keepOriginal = KeepOriginalCheckBox.IsChecked == true;
        ValidationText.IsVisible = false;
        if (append && (suffix.Length == 0 || suffix.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
        {
            ValidationText.Text = "Enter a non-empty suffix without filename separator characters.";
            ValidationText.IsVisible = true;
            return;
        }
        if (!append && keepOriginal && _rows.Any(row => row.UseCompressed && row.OutputThumb is not null
                && string.Equals(Path.GetExtension(row.Entry.Path), Path.GetExtension(row.OutputPath), StringComparison.OrdinalIgnoreCase)))
        {
            ValidationText.Text = "Enable a file name suffix to keep both files when their extensions match.";
            ValidationText.IsVisible = true;
            return;
        }
        Close(new CompressionFinalizeOptions(append, suffix, keepOriginal));
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close();
}
