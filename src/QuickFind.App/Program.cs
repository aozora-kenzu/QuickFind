using Avalonia;

namespace QuickFind.App;

/// <summary>
/// Titik awal eksekusi program desktop beserta penjaga single-instance.
/// </summary>
internal sealed class Program
{
    private const string MutexName = @"Local\QuickFind_SingleInstance_Mutex_v1";
    private const string ActivateEventName = @"Local\QuickFind_ActivateWindow_Event_v1";

    private static Mutex? _instanceMutex;
    private static EventWaitHandle? _activateEvent;
    private static bool _ownsMutex;
    private static volatile bool _isExiting;

    public static event Action? ActivateRequested;

    [STAThread]
    public static void Main(string[] args)
    {
        bool isElevating = args.Any(a => a.Equals("--elevated", StringComparison.OrdinalIgnoreCase));
        _instanceMutex = new Mutex(initiallyOwned: false, MutexName);

        try
        {
            try
            {
                TimeSpan waitTime = isElevating
                    ? TimeSpan.FromSeconds(5)
                    : TimeSpan.FromMilliseconds(150);
                _ownsMutex = _instanceMutex.WaitOne(waitTime, exitContext: false);
            }
            catch (AbandonedMutexException)
            {
                _ownsMutex = true;
            }

            if (!_ownsMutex)
            {
                // Beri sinyal ke instance yang sudah berjalan agar jendelanya diaktifkan kembali
                if (OperatingSystem.IsWindows())
                {
                    try
                    {
                        using var existingEvent = EventWaitHandle.OpenExisting(ActivateEventName);
                        existingEvent.Set();
                    }
                    catch
                    {
                        // Abaikan jika event belum siap atau berbeda tingkat akses
                    }
                }

                return;
            }

            _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
            StartActivationListener();

            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            _isExiting = true;
            ReleaseSingleInstance();
            _activateEvent?.Set();
            _activateEvent?.Dispose();
            _instanceMutex?.Dispose();
        }
    }

    public static void ReleaseSingleInstance()
    {
        if (!_ownsMutex || _instanceMutex == null)
        {
            return;
        }

        _ownsMutex = false;
        try
        {
            _instanceMutex.ReleaseMutex();
        }
        catch
        {
            // Abaikan jika mutex sudah dilepas oleh thread lain
        }
    }

    private static void StartActivationListener()
    {
        var listenerThread = new Thread(() =>
        {
            while (!_isExiting && _activateEvent != null)
            {
                try
                {
                    if (_activateEvent.WaitOne() && !_isExiting)
                    {
                        ActivateRequested?.Invoke();
                    }
                }
                catch
                {
                    break;
                }
            }
        })
        {
            IsBackground = true,
            Name = "QuickFindSingleInstanceListener"
        };

        listenerThread.Start();
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
