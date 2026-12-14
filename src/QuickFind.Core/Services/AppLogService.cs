using System.Text;
using QuickFind.Core.Models;

namespace QuickFind.Core.Services;

/// <summary>
/// Entri log aktivitas real-time yang ditampilkan di panel Live Logs dan disimpan ke data/logs/quickfind.log.
/// </summary>
public sealed record AppLogEntry(
    DateTime Timestamp,
    string Level,
    string Source,
    string Message)
{
    public string TimeText => Timestamp.ToString("HH:mm:ss");
    public string FormattedLine => $"[{Timestamp:yyyy-MM-dd HH:mm:ss}] [{Level}] [{Source}] {Message}";
}

/// <summary>
/// Layanan logging portable dengan rotasi otomatis 5 MB di data/logs/quickfind.log.
/// </summary>
public sealed class AppLogService
{
    private const long MaxLogBytes = 5 * 1024 * 1024;
    private const int MaxMemoryEntries = 500;
    private readonly object _lock = new();
    private readonly List<AppLogEntry> _entries = new(128);
    private readonly string _logFilePath;

    public AppLogService(string? logsDirectory = null)
    {
        string dir = string.IsNullOrWhiteSpace(logsDirectory)
            ? SettingsStore.ResolveLogsDirectory()
            : logsDirectory;
        Directory.CreateDirectory(dir);
        _logFilePath = Path.Combine(dir, "quickfind.log");
    }

    public string LogFilePath => _logFilePath;

    public event EventHandler<AppLogEntry>? EntryAdded;

    public IReadOnlyList<AppLogEntry> GetSnapshot()
    {
        lock (_lock)
        {
            return _entries.ToArray();
        }
    }

    public void Info(string source, string message) => Write("INFO", source, message);
    public void Ok(string source, string message) => Write("OK", source, message);
    public void Warn(string source, string message) => Write("WARN", source, message);
    public void Error(string source, string message) => Write("ERROR", source, message);

    public void ClearMemory()
    {
        lock (_lock)
        {
            _entries.Clear();
        }
    }

    public void Write(string level, string source, string message)
    {
        string normalizedLevel = string.IsNullOrWhiteSpace(level) ? "INFO" : level.Trim().ToUpperInvariant();
        string normalizedSource = string.IsNullOrWhiteSpace(source) ? "App" : source.Trim();
        string safeMessage = (message ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();

        var entry = new AppLogEntry(DateTime.Now, normalizedLevel, normalizedSource, safeMessage);

        lock (_lock)
        {
            _entries.Add(entry);
            if (_entries.Count > MaxMemoryEntries)
            {
                _entries.RemoveAt(0);
            }

            AppendToFileSafe(entry.FormattedLine);
        }

        EntryAdded?.Invoke(this, entry);
    }

    private void AppendToFileSafe(string line)
    {
        try
        {
            string? dir = Path.GetDirectoryName(_logFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            if (File.Exists(_logFilePath))
            {
                var info = new FileInfo(_logFilePath);
                if (info.Length >= MaxLogBytes)
                {
                    string rotatedPath = _logFilePath + ".1";
                    File.Move(_logFilePath, rotatedPath, overwrite: true);
                }
            }

            File.AppendAllText(_logFilePath, line + Environment.NewLine, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch
        {
            // Abaikan kegagalan tulis log jika media sedang tidak dapat ditulis
        }
    }
}
