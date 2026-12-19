using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Photon.App.Views;

namespace Photon.App.Services;

public sealed class DialogService
{
    public Task ShowErrorAsync(string title, string message) =>
        new DialogWindow(title, message, ["OK"]).ShowAsync(Owner());

    public async Task<bool> ConfirmAsync(string title, string message, string yes = "Yes", string no = "Cancel") =>
        await ChooseAsync(title, message, yes, no) == 0;

    public async Task<int> ChooseAsync(string title, string message, params string[] buttons) =>
        (await new DialogWindow(title, message, buttons).ShowAsync(Owner())).Button;

    public async Task<string?> PromptAsync(string title, string message, string initial, bool selectStemOnly = false)
    {
        var result = await new DialogWindow(title, message, ["OK", "Cancel"], initial, selectStemOnly).ShowAsync(Owner());
        return result.Button == 0 ? result.Text : null;
    }

    private static Window? Owner()
    {
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime lt) return null;
        return lt.Windows.FirstOrDefault(w => w.IsActive) ?? lt.MainWindow;
    }
}
