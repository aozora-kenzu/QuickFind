using Avalonia.Media;
using QuickFind.Core.Models;

namespace QuickFind.App.Services;

/// <summary>
/// Memetakan FileEntry ke nama ikon Hugeicons dan warna aksen GitHub Dark secara zero-allocation.
/// </summary>
public sealed class FileIconService
{
    private static readonly SolidColorBrush FolderBrush = new(Color.Parse("#e3b341"));
    private static readonly SolidColorBrush CodeBrush = new(Color.Parse("#58a6ff"));
    private static readonly SolidColorBrush ScriptBrush = new(Color.Parse("#3fb950"));
    private static readonly SolidColorBrush ImageBrush = new(Color.Parse("#bc8cff"));
    private static readonly SolidColorBrush VideoBrush = new(Color.Parse("#f85149"));
    private static readonly SolidColorBrush AudioBrush = new(Color.Parse("#d29922"));
    private static readonly SolidColorBrush ArchiveBrush = new(Color.Parse("#d29922"));
    private static readonly SolidColorBrush DatabaseBrush = new(Color.Parse("#bc8cff"));
    private static readonly SolidColorBrush TextBrush = new(Color.Parse("#e6edf3"));
    private static readonly SolidColorBrush DefaultBrush = new(Color.Parse("#8b949e"));

    private static readonly HashSet<string> CodeExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".csproj", ".sln", ".slnx", ".py", ".js", ".mjs", ".cjs", ".jsx",
        ".ts", ".tsx", ".json", ".html", ".htm", ".css", ".scss", ".java",
        ".php", ".rs", ".go", ".c", ".cpp", ".h", ".hpp", ".yaml", ".yml",
        ".xml", ".axaml", ".xaml", ".toml", ".vue", ".svelte"
    };

    private static readonly HashSet<string> ScriptExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".ps1", ".psm1", ".sh", ".bash", ".bat", ".cmd", ".exe", ".msi"
    };

    private static readonly HashSet<string> TextExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".markdown", ".pdf", ".doc", ".docx", ".rtf", ".csv", ".log", ".ini", ".cfg"
    };

    private static readonly HashSet<string> DatabaseExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".sql", ".db", ".sqlite", ".sqlite3", ".mdb"
    };

    private static readonly HashSet<string> ArchiveExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".zip", ".7z", ".rar", ".tar", ".gz", ".bz2", ".xz"
    };

    private static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".ico", ".svg"
    };

    private static readonly HashSet<string> VideoExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm"
    };

    private static readonly HashSet<string> AudioExts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".flac", ".aac", ".ogg", ".m4a"
    };

    public (string IconName, IBrush Brush) ResolveIcon(FileEntry entry)
    {
        if (entry.IsDirectory)
        {
            return ("folder", FolderBrush);
        }

        string ext = entry.Extension;
        if (string.IsNullOrEmpty(ext))
        {
            return string.Equals(entry.Name, "Dockerfile", StringComparison.OrdinalIgnoreCase)
                ? ("file-code", CodeBrush)
                : ("file", DefaultBrush);
        }

        if (CodeExts.Contains(ext))
        {
            return ("file-code", CodeBrush);
        }

        if (ScriptExts.Contains(ext))
        {
            return ("file-terminal", ScriptBrush);
        }

        if (ImageExts.Contains(ext))
        {
            return ("file-image", ImageBrush);
        }

        if (VideoExts.Contains(ext))
        {
            return ("file-video", VideoBrush);
        }

        if (AudioExts.Contains(ext))
        {
            return ("file-audio", AudioBrush);
        }

        if (ArchiveExts.Contains(ext))
        {
            return ("file-zip", ArchiveBrush);
        }

        if (DatabaseExts.Contains(ext))
        {
            return ("file-database", DatabaseBrush);
        }

        if (TextExts.Contains(ext))
        {
            return ("file-text", TextBrush);
        }

        return ("file", DefaultBrush);
    }
}
