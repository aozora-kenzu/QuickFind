using System.Text;
using QuickFind.Core.Models;

namespace QuickFind.Core.Services;

public enum PreviewKind
{
    None,
    Folder,
    Image,
    Text,
    MetadataOnly
}

public sealed record FilePreviewData(
    PreviewKind Kind,
    string Name,
    string FullPath,
    string TypeLabel,
    string FormattedSize,
    string CreatedDate,
    string ModifiedDate,
    string AttributesText,
    string? TextContent = null,
    bool IsTruncated = false,
    string? ImagePath = null,
    string? FolderSummary = null);

/// <summary>
/// Layanan pembentuk preview cepat asinkron untuk file teks/kode, gambar, dan ringkasan folder.
/// </summary>
public sealed class FilePreviewService
{
    private const int MaxTextBytes = 64 * 1024;

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".ico"
    };

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".json", ".xml", ".yaml", ".yml", ".cs", ".csproj", ".sln",
        ".axaml", ".xaml", ".py", ".js", ".ts", ".tsx", ".jsx", ".html", ".htm",
        ".css", ".scss", ".sql", ".sh", ".ps1", ".bat", ".cmd", ".ini", ".cfg",
        ".conf", ".toml", ".log", ".csv", ".rs", ".go", ".java", ".c", ".cpp",
        ".h", ".hpp", ".php", ".gitignore", ".env", ".dockerfile"
    };

    public async Task<FilePreviewData> LoadPreviewAsync(FileEntry entry, CancellationToken cancellationToken)
    {
        string path = entry.FullPath;

        if (entry.IsDirectory)
        {
            return await Task.Run(() => BuildFolderPreview(entry, path, cancellationToken), cancellationToken);
        }

        if (!File.Exists(path))
        {
            return new FilePreviewData(
                PreviewKind.MetadataOnly,
                entry.Name,
                path,
                "Missing File",
                entry.FormattedSize,
                "--",
                entry.FormattedDate,
                "Not Found");
        }

        var fi = new FileInfo(path);
        string created = fi.CreationTime.ToString("yyyy-MM-dd HH:mm:ss");
        string modified = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss");
        string size = FileEntry.FormatBytes(fi.Length);
        string attrs = fi.Attributes.ToString();

        if (ImageExtensions.Contains(entry.Extension))
        {
            return new FilePreviewData(
                PreviewKind.Image,
                entry.Name,
                path,
                $"Image ({entry.Extension.TrimStart('.').ToUpperInvariant()})",
                size,
                created,
                modified,
                attrs,
                ImagePath: path);
        }

        if (TextExtensions.Contains(entry.Extension) ||
            string.Equals(entry.Name, "Dockerfile", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(entry.Name, "LICENSE", StringComparison.OrdinalIgnoreCase))
        {
            var (text, truncated, isBinary) = await ReadTextSnippetAsync(path, cancellationToken);
            if (!isBinary)
            {
                return new FilePreviewData(
                    PreviewKind.Text,
                    entry.Name,
                    path,
                    string.IsNullOrEmpty(entry.Extension) ? "Text File" : $"{entry.Extension.TrimStart('.').ToUpperInvariant()} File",
                    size,
                    created,
                    modified,
                    attrs,
                    TextContent: text,
                    IsTruncated: truncated);
            }
        }

        return new FilePreviewData(
            PreviewKind.MetadataOnly,
            entry.Name,
            path,
            string.IsNullOrEmpty(entry.Extension) ? "File" : $"{entry.Extension.TrimStart('.').ToUpperInvariant()} File",
            size,
            created,
            modified,
            attrs);
    }

    private static FilePreviewData BuildFolderPreview(FileEntry entry, string path, CancellationToken ct)
    {
        if (!Directory.Exists(path))
        {
            return new FilePreviewData(
                PreviewKind.MetadataOnly,
                entry.Name,
                path,
                "Missing Folder",
                "--",
                "--",
                entry.FormattedDate,
                "Not Found");
        }

        var di = new DirectoryInfo(path);
        string created = di.CreationTime.ToString("yyyy-MM-dd HH:mm:ss");
        string modified = di.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss");
        string attrs = di.Attributes.ToString();

        int folderCount = 0;
        int fileCount = 0;
        bool capped = false;
        var sampleItems = new List<string>(16);

        try
        {
            foreach (FileSystemInfo item in di.EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = true }))
            {
                ct.ThrowIfCancellationRequested();
                if ((item.Attributes & FileAttributes.Directory) != 0)
                {
                    folderCount++;
                    if (sampleItems.Count < 15)
                    {
                        sampleItems.Add($"[DIR]  {item.Name}");
                    }
                }
                else
                {
                    fileCount++;
                    if (sampleItems.Count < 15)
                    {
                        sampleItems.Add($"[FILE] {item.Name}");
                    }
                }

                if (folderCount + fileCount >= 500)
                {
                    capped = true;
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Abaikan error akses folder
        }

        var sb = new StringBuilder();
        sb.AppendLine($"Folders: {folderCount}{(capped ? "+" : "")}  |  Files: {fileCount}{(capped ? "+" : "")}");
        sb.AppendLine(new string('-', 38));
        if (sampleItems.Count == 0)
        {
            sb.AppendLine("(Empty directory)");
        }
        else
        {
            foreach (string line in sampleItems)
            {
                sb.AppendLine(line);
            }

            if (folderCount + fileCount > sampleItems.Count)
            {
                sb.AppendLine("...");
            }
        }

        return new FilePreviewData(
            PreviewKind.Folder,
            entry.Name,
            path,
            "Directory",
            $"{folderCount + fileCount}{(capped ? "+" : "")} items",
            created,
            modified,
            attrs,
            FolderSummary: sb.ToString());
    }

    private static async Task<(string Content, bool Truncated, bool IsBinary)> ReadTextSnippetAsync(
        string path,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 8192, useAsync: true);
            byte[] buffer = new byte[MaxTextBytes];
            int read = await fs.ReadAsync(buffer.AsMemory(0, MaxTextBytes), cancellationToken);
            bool truncated = fs.Length > read;

            // Deteksi byte NUL sebagai indikasi file biner agar tidak merusak tampilan teks
            int checkLen = Math.Min(read, 4096);
            for (int i = 0; i < checkLen; i++)
            {
                if (buffer[i] == 0)
                {
                    return (string.Empty, false, true);
                }
            }

            string text = Encoding.UTF8.GetString(buffer, 0, read);
            return (text, truncated, false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return ($"Unable to read preview: {ex.Message}", false, false);
        }
    }
}
