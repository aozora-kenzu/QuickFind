using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using QuickFind.App.ViewModels;
using QuickFind.App.Views;
using QuickFind.Core.Models;
using QuickFind.Core.Services;

namespace QuickFind.App;

/// <summary>
/// Titik masuk lifecycle aplikasi Avalonia QuickFind beserta pencatatan crash tak terduga ke data/logs/quickfind.log.
/// </summary>
public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            string reason = args.ExceptionObject?.ToString() ?? "Unknown unhandled exception";
            try
            {
                var fallbackLog = new AppLogService();
                fallbackLog.Error("Crash", $"Unhandled exception (terminating={args.IsTerminating}): {reason}");
            }
            catch
            {
                // Abaikan jika gagal menulis crash log
            }
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            args.SetObserved();
            try
            {
                var fallbackLog = new AppLogService();
                fallbackLog.Warn("Task", $"Unobserved task exception: {args.Exception.GetBaseException().Message}");
            }
            catch
            {
                // Abaikan jika gagal menulis log task
            }
        };

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            try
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
            catch (Exception ex)
            {
                try
                {
                    string logPath = Path.Combine(SettingsStore.ResolveLogsDirectory(), "quickfind.log");
                    File.AppendAllText(
                        logPath,
                        $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [ERROR] [Startup] Failed to initialize UI: {ex}{Environment.NewLine}");
                }
                catch
                {
                    // Abaikan jika gagal menulis startup log
                }

                throw;
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
