using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Cogas.Services;
using Cogas.ViewModels;
using Cogas.Views;

namespace Cogas;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = new AppServices();
            desktop.MainWindow = new MainWindow { DataContext = new MainWindowViewModel(services) };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
