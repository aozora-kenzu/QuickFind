using System.Text.Json;
using System.Text.Json.Serialization;

namespace QuickFind.Core.Models;

/// <summary>
/// Mode tema tampilan aplikasi.
/// </summary>
public enum ThemeMode
{
    System,
    Dark,
    Light
}

/// <summary>
/// Konfigurasi portable aplikasi QuickFind.
/// </summary>
public sealed class AppSettings
{
    public ThemeMode Theme { get; set; } = ThemeMode.Dark;
    public bool IsPreviewVisible { get; set; } = true;
    public bool IsMaximized { get; set; } = false;
    public double WindowWidth { get; set; } = 1220;
    public double WindowHeight { get; set; } = 760;
    public double PreviewWidth { get; set; } = 350;
    public List<string> ExcludedDirectories { get; set; } =
    [
        "$Recycle.Bin",
        "System Volume Information",
        "$WinREAgent"
    ];
}

/// <summary>
/// Source-generated JSON context agar serialisasi tetap kompatibel dan ringan di single-file build.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
internal partial class AppSettingsJsonContext : JsonSerializerContext
{
}

/// <summary>
/// Penyimpan pengaturan portable di folder data aplikasi dengan fallback ke LocalAppData.
/// </summary>
public static class SettingsStore
{
    private const string FileName = "settings.json";

    public static string ResolveDataDirectory()
    {
        // Gunakan folder data di sebelah .exe agar benar-benar portable
        string portableDir = Path.Combine(AppContext.BaseDirectory, "data");
        if (IsDirectoryWritable(portableDir))
        {
            return portableDir;
        }

        string fallbackDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "QuickFind");
        Directory.CreateDirectory(fallbackDir);
        return fallbackDir;
    }

    public static AppSettings Load()
    {
        try
        {
            string path = Path.Combine(ResolveDataDirectory(), FileName);
            if (!File.Exists(path))
            {
                return new AppSettings();
            }

            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize(json, AppSettingsJsonContext.Default.AppSettings) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            string dir = ResolveDataDirectory();
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, FileName);
            string json = JsonSerializer.Serialize(settings, AppSettingsJsonContext.Default.AppSettings);
            File.WriteAllText(path, json);
        }
        catch
        {
            // Abaikan error tulis jika media benar-benar terkunci
        }
    }

    private static bool IsDirectoryWritable(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            string probe = Path.Combine(dir, $".write_test_{Guid.NewGuid():N}");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
