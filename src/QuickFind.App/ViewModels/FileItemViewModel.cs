using Avalonia.Media;
using QuickFind.Core.Models;

namespace QuickFind.App.ViewModels;

/// <summary>
/// Pembungkus FileEntry untuk pengikatan cepat pada DataGrid tervirtualisasi.
/// </summary>
public sealed class FileItemViewModel
{
    public FileItemViewModel(FileEntry entry, IImage? svgIcon, Geometry? fallbackGeometry)
    {
        Entry = entry;
        SvgIcon = svgIcon;
        FallbackGeometry = fallbackGeometry;
    }

    public FileEntry Entry { get; }
    public IImage? SvgIcon { get; }
    public Geometry? FallbackGeometry { get; }

    public bool HasSvgIcon => SvgIcon != null;
    public bool UseFallbackIcon => SvgIcon == null;

    public string Name => Entry.Name;
    public string ParentPath => Entry.ParentPath;
    public string FullPath => Entry.FullPath;
    public string FormattedSize => Entry.FormattedSize;
    public string FormattedDate => Entry.FormattedDate;
    public bool IsDirectory => Entry.IsDirectory;
}
