using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Photon.App.Services;
using Photon.App.ViewModels;
using Photon.App.Views;
using Photon.Core.Imaging;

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
            var launchFile = (desktop.Args ?? []).FirstOrDefault(a => File.Exists(a) && ImageFormats.IsSupported(Path.GetExtension(a)));
            var main = new MainViewModel(services, launchFile);
            desktop.Exit += (_, _) => main.Shutdown();
            if (launchFile is not null)
                new LaunchViewer(desktop, main).Start();
            else
                desktop.MainWindow = new MainWindow { DataContext = main };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
