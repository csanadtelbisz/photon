using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Photon.App.Services;
using Photon.App.ViewModels;
using Photon.App.Views;

namespace Photon.App;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = new AppServices();
            services.ApplySettings();
            var main = new MainViewModel(services);
            desktop.MainWindow = new MainWindow { DataContext = main };
            desktop.Exit += (_, _) => main.Shutdown();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
