using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using QuickFind.App.ViewModels;
using QuickFind.App.Views;

namespace QuickFind.App;

/// <summary>
/// Titik masuk lifecycle aplikasi Avalonia QuickFind.
/// </summary>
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
            var vm = new MainWindowViewModel();
            var mainWindow = new MainWindow
            {
                DataContext = vm
            };

            Program.ActivateRequested += () =>
            {
                Dispatcher.UIThread.Post(mainWindow.RestoreAndActivate);
            };

            desktop.MainWindow = mainWindow;
            desktop.Exit += (_, _) => vm.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
