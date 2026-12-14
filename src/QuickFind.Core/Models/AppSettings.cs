using System.Text.Json;
using System.Text.Json.Serialization;

namespace QuickFind.Core.Models;

/// <summary>
/// Konfigurasi portable aplikasi QuickFind yang disimpan di data/settings.json.
/// </summary>
public sealed class AppSettings
{
    public List<string> ExcludedDirectories { get; set; } =
    [
        "$Recycle.Bin",
        "System Volume Information",
        "$WinREAgent"
    ];
}

/// <summary>
/// State geometri jendela dan tata letak panel portable di data/window-state.json.
/// </summary>
public sealed class WindowStateData
{
    public double Width { get; set; } = 1220;
    public double Height { get; set; } = 760;
    public int? X { get; set; }
    public int? Y { get; set; }
    public bool IsMaximized { get; set; }
    public bool IsPreviewVisible { get; set; } = true;
    public double PreviewWidth { get; set; } = 350;
    public bool IsLogsVisible { get; set; }
    public double LogsHeight { get; set; } = 170;
}

/// <summary>
/// Source-generated JSON context agar serialisasi tetap kompatibel dan ringan di single-file build.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(WindowStateData))]
internal partial class AppSettingsJsonContext : JsonSerializerContext
{
}

/// <summary>
/// Penyimpan pengaturan dan state jendela 100% portable di folder data/ sebelah .exe (zero Registry &amp; zero %AppData%).
/// </summary>
public static class SettingsStore
{
    private const string SettingsFileName = "settings.json";
    private const string WindowStateFileName = "window-state.json";
    private static readonly object IoLock = new();

    public static string ResolveDataDirectory(string? baseDirectory = null)
    {
        string root = string.IsNullOrWhiteSpace(baseDirectory)
            ? AppContext.BaseDirectory
            : baseDirectory;
        string portableDir = Path.Combine(root, "data");
        Directory.CreateDirectory(portableDir);
        return portableDir;
    }

    public static string ResolveLogsDirectory(string? baseDirectory = null)
    {
        string logsDir = Path.Combine(ResolveDataDirectory(baseDirectory), "logs");
        Directory.CreateDirectory(logsDir);
        return logsDir;
    }

    public static string ResolveUpdatesDirectory(string? baseDirectory = null)
    {
        string updatesDir = Path.Combine(ResolveDataDirectory(baseDirectory), "updates");
        Directory.CreateDirectory(updatesDir);
        return updatesDir;
    }

    public static AppSettings Load(string? dataDirectory = null)
    {
        lock (IoLock)
        {
            try
            {
                string dir = string.IsNullOrWhiteSpace(dataDirectory)
                    ? ResolveDataDirectory()
                    : dataDirectory;
                string path = Path.Combine(dir, SettingsFileName);
                if (!File.Exists(path))
                {
                    return new AppSettings();
                }

                string json = File.ReadAllText(path);
                AppSettings? loaded = JsonSerializer.Deserialize(json, AppSettingsJsonContext.Default.AppSettings);
                if (loaded == null)
                {
                    return new AppSettings();
                }

                loaded.ExcludedDirectories ??=
                [
                    "$Recycle.Bin",
                    "System Volume Information",
                    "$WinREAgent"
                ];

                return loaded;
            }
            catch
            {
                return new AppSettings();
            }
        }
    }

    public static void Save(AppSettings settings, string? dataDirectory = null)
    {
        lock (IoLock)
        {
            try
            {
                string dir = string.IsNullOrWhiteSpace(dataDirectory)
                    ? ResolveDataDirectory()
                    : dataDirectory;
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, SettingsFileName);
                string json = JsonSerializer.Serialize(settings, AppSettingsJsonContext.Default.AppSettings);
                WriteAtomicText(path, json);
            }
            catch
            {
                // Abaikan error tulis jika direktori portable sedang terkunci
            }
        }
    }

    public static WindowStateData LoadWindowState(string? dataDirectory = null)
    {
        lock (IoLock)
        {
            try
            {
                string dir = string.IsNullOrWhiteSpace(dataDirectory)
                    ? ResolveDataDirectory()
                    : dataDirectory;
                string path = Path.Combine(dir, WindowStateFileName);
                if (!File.Exists(path))
                {
                    return new WindowStateData();
                }

                string json = File.ReadAllText(path);
                return JsonSerializer.Deserialize(json, AppSettingsJsonContext.Default.WindowStateData)
                    ?? new WindowStateData();
            }
            catch
            {
                return new WindowStateData();
            }
        }
    }

    public static void SaveWindowState(WindowStateData state, string? dataDirectory = null)
    {
        lock (IoLock)
        {
            try
            {
                string dir = string.IsNullOrWhiteSpace(dataDirectory)
                    ? ResolveDataDirectory()
                    : dataDirectory;
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, WindowStateFileName);
                string json = JsonSerializer.Serialize(state, AppSettingsJsonContext.Default.WindowStateData);
                WriteAtomicText(path, json);
            }
            catch
            {
                // Abaikan error tulis jika direktori portable sedang terkunci
            }
        }
    }

    private static void WriteAtomicText(string targetPath, string content)
    {
        string tempPath = targetPath + ".tmp";
        File.WriteAllText(tempPath, content);
        File.Move(tempPath, targetPath, overwrite: true);
    }
}
