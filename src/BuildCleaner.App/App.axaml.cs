using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using BuildCleaner.App.Views;
using BuildCleaner.Core.Scanning;
using BuildCleaner.Core.Storage;
using BuildCleaner.Core.Updates;

namespace BuildCleaner.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            PortableStorage storage = new();
            ScanRegistry registry = new();
            BuildCacheScanner scanner = new(registry);
            GitHubUpdateService updater = new();

            MainWindow mainWindow = new(storage, registry, scanner, updater);
            desktop.MainWindow = mainWindow;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
