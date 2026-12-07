using System.Collections.Concurrent;
using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Svg.Skia;
using QuickFind.Core.Models;

namespace QuickFind.App.Services;

/// <summary>
/// Menyediakan ikon SVG dari koleksi thesvg dan fallback ikon vektor berdasarkan ekstensi berkas.
/// </summary>
public sealed class FileIconService
{
    private readonly ConcurrentDictionary<string, IImage?> _svgCache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, string> ExtensionToSvgName = new(StringComparer.OrdinalIgnoreCase)
    {
        [".cs"] = "csharp",
        [".csproj"] = "dotnet",
        [".sln"] = "dotnet",
        [".slnx"] = "dotnet",
        [".py"] = "python",
        [".js"] = "javascript",
        [".mjs"] = "javascript",
        [".cjs"] = "javascript",
        [".jsx"] = "javascript",
        [".ts"] = "typescript",
        [".tsx"] = "typescript",
        [".json"] = "json",
        [".md"] = "markdown",
        [".markdown"] = "markdown",
        [".html"] = "html5",
        [".htm"] = "html5",
        [".css"] = "css3",
        [".scss"] = "css3",
        [".java"] = "java",
        [".pdf"] = "pdf",
        [".zip"] = "7zip",
        [".7z"] = "7zip",
        [".rar"] = "7zip",
        [".tar"] = "7zip",
        [".gz"] = "7zip",
        [".ps1"] = "powershell",
        [".psm1"] = "powershell",
        [".sh"] = "gnu-bash",
        [".bash"] = "gnu-bash",
        [".php"] = "php",
        [".rs"] = "rust",
        [".go"] = "go",
        [".c"] = "cplusplus",
        [".cpp"] = "cplusplus",
        [".h"] = "cplusplus",
        [".hpp"] = "cplusplus",
        [".sql"] = "sqlite",
        [".db"] = "sqlite",
        [".sqlite"] = "sqlite",
        [".yaml"] = "yaml",
        [".yml"] = "yaml",
        [".xml"] = "xml",
        [".axaml"] = "xml",
        [".xaml"] = "xml",
        [".exe"] = "windows11",
        [".msi"] = "windows11",
        [".gitignore"] = "git",
        [".gitattributes"] = "git"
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

    public IImage? GetSvgIcon(FileEntry entry)
    {
        string? iconName = null;
        if (entry.IsDirectory)
        {
            iconName = "azure-folder-blank";
        }
        else if (string.Equals(entry.Name, "Dockerfile", StringComparison.OrdinalIgnoreCase))
        {
            iconName = "docker";
        }
        else if (!string.IsNullOrEmpty(entry.Extension) &&
                 ExtensionToSvgName.TryGetValue(entry.Extension, out string? mapped))
        {
            iconName = mapped;
        }

        return iconName == null ? null : LoadSvgByName(iconName);
    }

    public IImage? LoadSvgByName(string iconName)
    {
        return _svgCache.GetOrAdd(iconName, static name =>
        {
            try
            {
                var uri = new Uri($"avares://QuickFind.App/Assets/Icons/thesvg/{name}.svg");
                if (!AssetLoader.Exists(uri))
                {
                    return null;
                }

                using Stream stream = AssetLoader.Open(uri);
                SvgSource source = SvgSource.LoadFromStream(stream);
                return new SvgImage { Source = source };
            }
            catch
            {
                return null;
            }
        });
    }

    public Geometry? GetFallbackGeometry(FileEntry entry)
    {
        string resourceKey = "IconFileGeneric";
        if (entry.IsDirectory)
        {
            resourceKey = "IconFolderGeneric";
        }
        else if (ImageExts.Contains(entry.Extension))
        {
            resourceKey = "IconImageFile";
        }
        else if (VideoExts.Contains(entry.Extension))
        {
            resourceKey = "IconVideoFile";
        }
        else if (AudioExts.Contains(entry.Extension))
        {
            resourceKey = "IconAudioFile";
        }

        if (Application.Current?.TryGetResource(resourceKey, Application.Current.ActualThemeVariant, out object? res) == true &&
            res is Geometry geo)
        {
            return geo;
        }

        return null;
    }
}
