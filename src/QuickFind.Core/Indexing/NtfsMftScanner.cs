using System.ComponentModel;
using System.Runtime.InteropServices;
using QuickFind.Core.Models;

namespace QuickFind.Core.Indexing;

/// <summary>
/// Pemindai NTFS Master File Table (MFT) berkecepatan tinggi melalui Win32 FSCTL_ENUM_USN_DATA.
/// Memerlukan hak akses Administrator.
/// </summary>
public sealed class NtfsMftScanner
{
    private const uint GENERIC_READ = 0x80000000;
    private const uint FILE_SHARE_READ = 0x00000001;
    private const uint FILE_SHARE_WRITE = 0x00000002;
    private const uint FILE_SHARE_DELETE = 0x00000004;
    private const uint OPEN_EXISTING = 3;
    private const uint FSCTL_QUERY_USN_JOURNAL = 0x000900f4;
    private const uint FSCTL_ENUM_USN_DATA = 0x000900b3;
    private const uint FILE_ATTRIBUTE_DIRECTORY = 0x00000010;
    private const int ERROR_HANDLE_EOF = 38;
    private static readonly IntPtr INVALID_HANDLE_VALUE = new(-1);

    /// <summary>
    /// Membaca seluruh entri file dan folder dari drive NTFS (mis. "C:\").
    /// </summary>
    public List<FileEntry> ScanDrive(
        string driveRoot,
        StringInternPool internPool,
        IReadOnlySet<string>? excludedDirs,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("NTFS MFT scanning is only supported on Windows.");
        }

        string driveLetter = driveRoot.TrimEnd('\\');
        if (driveLetter.Length < 2 || driveLetter[1] != ':')
        {
            throw new ArgumentException($"Invalid drive root: {driveRoot}", nameof(driveRoot));
        }

        string volumePath = $@"\\.\{driveLetter}";
        IntPtr volumeHandle = CreateFileW(
            volumePath,
            GENERIC_READ,
            FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
            IntPtr.Zero,
            OPEN_EXISTING,
            0,
            IntPtr.Zero);

        if (volumeHandle == INVALID_HANDLE_VALUE)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"Failed to open volume {volumePath}.");
        }

        const int bufferSize = 64 * 1024;
        IntPtr buffer = Marshal.AllocHGlobal(bufferSize);

        try
        {
            // Ambil informasi jurnal USN untuk mengetahui NextUsn batas atas
            var journalData = new USN_JOURNAL_DATA_V0();
            int journalSize = Marshal.SizeOf<USN_JOURNAL_DATA_V0>();
            IntPtr journalPtr = Marshal.AllocHGlobal(journalSize);
            long highUsn = long.MaxValue;

            try
            {
                if (DeviceIoControl(
                    volumeHandle,
                    FSCTL_QUERY_USN_JOURNAL,
                    IntPtr.Zero,
                    0,
                    journalPtr,
                    (uint)journalSize,
                    out _,
                    IntPtr.Zero))
                {
                    journalData = Marshal.PtrToStructure<USN_JOURNAL_DATA_V0>(journalPtr);
                    highUsn = journalData.NextUsn;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(journalPtr);
            }

            var enumData = new MFT_ENUM_DATA_V0
            {
                StartFileReferenceNumber = 0,
                LowUsn = 0,
                HighUsn = highUsn
            };

            int enumSize = Marshal.SizeOf<MFT_ENUM_DATA_V0>();
            IntPtr enumPtr = Marshal.AllocHGlobal(enumSize);

            // Simpan peta FRN -> (ParentFrn, Nama) dan daftar sementara entri
            var directories = new Dictionary<ulong, (ulong ParentFrn, string Name)>(65536);
            var rawItems = new List<(ulong ParentFrn, string Name, bool IsDirectory)>(262144);

            try
            {
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Marshal.StructureToPtr(enumData, enumPtr, false);

                    bool ok = DeviceIoControl(
                        volumeHandle,
                        FSCTL_ENUM_USN_DATA,
                        enumPtr,
                        (uint)enumSize,
                        buffer,
                        bufferSize,
                        out uint bytesReturned,
                        IntPtr.Zero);

                    if (!ok)
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error == ERROR_HANDLE_EOF)
                        {
                            break;
                        }

                        throw new Win32Exception(error, $"FSCTL_ENUM_USN_DATA failed on {volumePath} (Win32 error {error}).");
                    }

                    if (bytesReturned <= 8)
                    {
                        break;
                    }

                    // 8 byte pertama berisi StartFileReferenceNumber untuk halaman berikutnya
                    ulong nextStartFrn = (ulong)Marshal.ReadInt64(buffer);
                    int offset = 8;

                    while (offset + 60 <= bytesReturned)
                    {
                        // Baca field USN_RECORD_V2 dengan offset eksplisit agar aman di x64
                        int recordLength = Marshal.ReadInt32(buffer, offset);
                        if (recordLength <= 0 || offset + recordLength > bytesReturned)
                        {
                            break;
                        }

                        ulong frn = (ulong)Marshal.ReadInt64(buffer, offset + 8);
                        ulong parentFrn = (ulong)Marshal.ReadInt64(buffer, offset + 16);
                        uint attributes = (uint)Marshal.ReadInt32(buffer, offset + 52);
                        short nameLength = Marshal.ReadInt16(buffer, offset + 56);
                        short nameOffset = Marshal.ReadInt16(buffer, offset + 58);

                        if (nameLength > 0 && offset + nameOffset + nameLength <= bytesReturned)
                        {
                            string name = Marshal.PtrToStringUni(
                                IntPtr.Add(buffer, offset + nameOffset),
                                nameLength / 2) ?? string.Empty;

                            if (!string.IsNullOrEmpty(name) && !name.StartsWith('$'))
                            {
                                bool isDir = (attributes & FILE_ATTRIBUTE_DIRECTORY) != 0;
                                if (isDir)
                                {
                                    directories[frn] = (parentFrn, name);
                                }

                                rawItems.Add((parentFrn, name, isDir));
                            }
                        }

                        offset += recordLength;
                    }

                    if (rawItems.Count % 25000 < 512)
                    {
                        progress?.Report(rawItems.Count);
                    }

                    enumData.StartFileReferenceNumber = nextStartFrn;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(enumPtr);
            }

            // Rekonstruksi path folder secara O(N) menggunakan memoization + deteksi siklus
            string normalizedRoot = driveLetter + "\\";
            var pathCache = new Dictionary<ulong, string>(directories.Count + 1);
            var visited = new HashSet<ulong>();

            string ResolveParentPath(ulong frn)
            {
                if (pathCache.TryGetValue(frn, out string? cached))
                {
                    return cached;
                }

                visited.Clear();
                var chain = new Stack<ulong>();
                ulong current = frn;
                string? basePath = null;

                while (true)
                {
                    if (pathCache.TryGetValue(current, out string? known))
                    {
                        basePath = known;
                        break;
                    }

                    if (!directories.TryGetValue(current, out var info))
                    {
                        // Jika induk tidak ditemukan di peta direktori, itu adalah root volume
                        basePath = normalizedRoot;
                        break;
                    }

                    if (!visited.Add(current) || info.ParentFrn == current)
                    {
                        // Hindari siklus tak terbatas
                        basePath = normalizedRoot;
                        break;
                    }

                    chain.Push(current);
                    current = info.ParentFrn;
                }

                string built = basePath ?? normalizedRoot;
                while (chain.Count > 0)
                {
                    ulong nodeFrn = chain.Pop();
                    var nodeInfo = directories[nodeFrn];
                    built = built.EndsWith('\\')
                        ? built + nodeInfo.Name
                        : built + "\\" + nodeInfo.Name;
                    pathCache[nodeFrn] = internPool.Intern(built);
                }

                return internPool.Intern(built);
            }

            var results = new List<FileEntry>(rawItems.Count);
            foreach (var item in rawItems)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (excludedDirs != null && excludedDirs.Contains(item.Name) && item.IsDirectory)
                {
                    continue;
                }

                string parentPath = ResolveParentPath(item.ParentFrn);

                // Lewati item di dalam folder yang dikecualikan
                if (IsInsideExcludedDirectory(parentPath, excludedDirs))
                {
                    continue;
                }

                string ext = item.IsDirectory
                    ? string.Empty
                    : internPool.Intern(Path.GetExtension(item.Name).ToLowerInvariant());

                results.Add(new FileEntry(
                    item.Name,
                    parentPath,
                    ext,
                    item.IsDirectory,
                    size: -1,
                    modifiedTicks: 0));
            }

            return results;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
            CloseHandle(volumeHandle);
        }
    }

    private static bool IsInsideExcludedDirectory(string parentPath, IReadOnlySet<string>? excludedDirs)
    {
        if (excludedDirs == null || excludedDirs.Count == 0)
        {
            return false;
        }

        foreach (string excluded in excludedDirs)
        {
            if (parentPath.Contains($"\\{excluded}\\", StringComparison.OrdinalIgnoreCase) ||
                parentPath.EndsWith($"\\{excluded}", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct USN_JOURNAL_DATA_V0
    {
        public ulong UsnJournalID;
        public long FirstUsn;
        public long NextUsn;
        public long LowestValidUsn;
        public long MaxUsn;
        public ulong MaximumSize;
        public ulong AllocationDelta;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MFT_ENUM_DATA_V0
    {
        public ulong StartFileReferenceNumber;
        public long LowUsn;
        public long HighUsn;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        IntPtr hDevice,
        uint dwIoControlCode,
        IntPtr lpInBuffer,
        uint nInBufferSize,
        IntPtr lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);
}
