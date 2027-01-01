using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Photon.App.ViewModels;

namespace Photon.App.Views;

public partial class PreferencesTab : UserControl
{
    public PreferencesTab()
    {
        InitializeComponent();
    }

    private async void OnBannerHelp(object? sender, RoutedEventArgs e)
    {
        var owner = TopLevel.GetTopLevel(this) as Window;
        if (owner is null) return;
        var close = new Button { Content = "Close", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, MinWidth = 90 };
        var dialog = new Window
        {
            Title = "Custom banner templates",
            Width = 560,
            Height = 410,
            MinWidth = 460,
            MinHeight = 320,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(20),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = "Use $ followed by an EXIF tag name or built-in variable. Static text is copied as written." },
                    new TextBlock { Text = "Built-in variables", FontWeight = Avalonia.Media.FontWeight.Bold },
                    new TextBlock { Text = "$PhotonOrderInCurrentSort — one-based position in the current sort.\n$PhotonNumberOfEntriesInCurrentScope — number of files in the current view.\n$PhotonScale — current image zoom percentage.\n$FileName — current file name." },
                    new TextBlock { Text = "Functions", FontWeight = Avalonia.Media.FontWeight.Bold },
                    new TextBlock { Text = "$Deduplicate(template) removes repeated words and separates model suffixes such as GalaxyA56 into Galaxy A56. $CapitalizeWords(template) uppercases the first character of each word. Both functions can contain nested variables or functions." },
                    new TextBlock { Text = "Fallbacks", FontWeight = Avalonia.Media.FontWeight.Bold },
                    new TextBlock { Text = "Use a pipe after a variable to show an alternative if its value is missing. Parentheses delimit the alternative: $ImageSize | ($ExifImageWidth×$ExifImageHeight). Parentheses elsewhere are literal text." },
                    new TextBlock { Text = "Escape a literal pipe or backslash as \\| or \\\\." },
                    close,
                },
            },
        };
        close.Click += (_, _) => dialog.Close();
        await dialog.ShowDialog(owner);
    }

    private async void OnAddExternalApp(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not ExternalAppsPreference preference) return;
        var files = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select external application file",
            AllowMultiple = false,
        });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path) preference.Add(path);
    }

    private async void OnExternalAppsHelp(object? sender, RoutedEventArgs e)
    {
        var owner = TopLevel.GetTopLevel(this) as Window;
        if (owner is null) return;
        var close = new Button { Content = "Close", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, MinWidth = 90 };
        var dialog = new Window
        {
            Title = "External app parameters",
            Width = 560,
            Height = 410,
            MinWidth = 460,
            MinHeight = 320,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(20),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = "Parameters are expanded using the same syntax as full screen banner templates. Values are passed as separate application arguments, with quotes grouping spaces." },
                    new TextBlock { Text = "Built-in variables", FontWeight = Avalonia.Media.FontWeight.Bold },
                    new TextBlock { Text = "$FileName — selected file name.\n$FilePath — selected file’s full absolute path.\n$DirectoryPath — absolute directory containing the file.\n$PhotonOrderInCurrentSort — one-based position in the current sort.\n$PhotonNumberOfEntriesInCurrentScope — number of files in the current view.\n$PhotonScale — current image zoom percentage." },
                    new TextBlock { Text = "EXIF tag names are also available, for example $ExifImageWidth. Use $Tag | (fallback) when the tag may be absent. Escape literal pipe and backslash as \\| and \\\\." },
                    close,
                },
            },
        };
        close.Click += (_, _) => dialog.Close();
        await dialog.ShowDialog(owner);
    }
}
