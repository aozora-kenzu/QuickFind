using Avalonia.Media;
using QuickFind.Core.Models;

namespace QuickFind.App.ViewModels;

/// <summary>
/// Pembungkus FileEntry untuk pengikatan cepat pada DataGrid tervirtualisasi dengan HugeIcon.
/// </summary>
public sealed class FileItemViewModel
{
    public FileItemViewModel(FileEntry entry, string iconName, IBrush iconBrush)
    {
        Entry = entry;
        IconName = iconName;
        IconBrush = iconBrush;
    }

    public FileEntry Entry { get; }
    public string IconName { get; }
    public IBrush IconBrush { get; }

    public string Name => Entry.Name;
    public string ParentPath => Entry.ParentPath;
    public string FullPath => Entry.FullPath;
    public string FormattedSize => Entry.FormattedSize;
    public string FormattedDate => Entry.FormattedDate;
    public bool IsDirectory => Entry.IsDirectory;
}
