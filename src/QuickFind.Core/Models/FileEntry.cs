using System.Runtime.InteropServices;

namespace QuickFind.Core.Models;

/// <summary>
/// Representasi ringan dari satu file atau folder dalam indeks pencarian.
/// </summary>
public sealed class FileEntry
{
    public FileEntry(
        string name,
        string parentPath,
        string extension,
        bool isDirectory,
        long size = -1,
        long modifiedTicks = 0)
    {
        Name = name;
        ParentPath = parentPath;
        Extension = extension;
        IsDirectory = isDirectory;
        Size = size;
        ModifiedTicks = modifiedTicks;
    }

    public string Name { get; }
    public string ParentPath { get; }
    public string Extension { get; }
    public bool IsDirectory { get; }

    // Nilai -1 menandakan ukuran belum dimuat (khusus mode NTFS MFT)
    public long Size { get; private set; }

    // Nilai 0 menandakan tanggal modifikasi belum dimuat (UTC ticks)
    public long ModifiedTicks { get; private set; }

    public string FullPath => string.IsNullOrEmpty(ParentPath)
        ? Name
        : Path.Combine(ParentPath, Name);

    public string FormattedSize
    {
        get
        {
            if (IsDirectory || Size < 0)
            {
                return "--";
            }

            return FormatBytes(Size);
        }
    }

    public string FormattedDate
    {
        get
        {
            if (ModifiedTicks <= 0)
            {
                return "--";
            }

            DateTime localTime = new DateTime(ModifiedTicks, DateTimeKind.Utc).ToLocalTime();
            return localTime.ToString("yyyy-MM-dd HH:mm");
        }
    }

    /// <summary>
    /// Memuat ukuran dan tanggal modifikasi secara malas (lazy) menggunakan Win32 GetFileAttributesExW.
    /// </summary>
    public void EnsureMetadataLoaded()
    {
        if (ModifiedTicks > 0 && (IsDirectory || Size >= 0))
        {
            return;
        }

        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        if (GetFileAttributesExW(FullPath, 0, out WIN32_FILE_ATTRIBUTE_DATA data))
        {
            long fileTime = ((long)data.ftLastWriteTimeHigh << 32) | (uint)data.ftLastWriteTimeLow;
            if (fileTime > 0)
            {
                ModifiedTicks = DateTime.FromFileTimeUtc(fileTime).Ticks;
            }

            if (!IsDirectory)
            {
                Size = ((long)data.nFileSizeHigh << 32) | (uint)data.nFileSizeLow;
            }
        }
        else
        {
            // Tandai agar tidak mencoba berulang kali pada file sistem yang terkunci
            if (ModifiedTicks == 0)
            {
                ModifiedTicks = -1;
            }
        }
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes < 0)
        {
            return "--";
        }

        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unitIndex = 0;

        while (value >= 1024 && unitIndex < units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }

        return unitIndex == 0
            ? $"{bytes} B"
            : $"{value:0.##} {units[unitIndex]}";
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WIN32_FILE_ATTRIBUTE_DATA
    {
        public uint dwFileAttributes;
        public uint ftCreationTimeLow;
        public uint ftCreationTimeHigh;
        public uint ftLastAccessTimeLow;
        public uint ftLastAccessTimeHigh;
        public uint ftLastWriteTimeLow;
        public uint ftLastWriteTimeHigh;
        public uint nFileSizeHigh;
        public uint nFileSizeLow;
    }

    [DllImport("kernel32.dll", EntryPoint = "GetFileAttributesExW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileAttributesExW(
        string lpFileName,
        int fInfoLevelId,
        out WIN32_FILE_ATTRIBUTE_DATA lpFileInformation);
}
