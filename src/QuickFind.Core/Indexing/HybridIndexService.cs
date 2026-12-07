using System.Security.Principal;
using QuickFind.Core.Models;

namespace QuickFind.Core.Indexing;

/// <summary>
/// Argumen laporan status proses indexing.
/// </summary>
public sealed record IndexStatusEventArgs(
    IndexMode Mode,
    bool IsIndexing,
    int TotalCount,
    string StatusMessage);

/// <summary>
/// Layanan indexing hybrid: memuat cache instan saat startup, memilih NTFS MFT (Admin) atau Parallel Scan,
/// serta menjaga sinkronisasi real-time via FileSystemWatcher.
/// </summary>
public sealed class HybridIndexService : IDisposable
{
    private readonly NtfsMftScanner _mftScanner = new();
    private readonly ParallelFileSystemScanner _parallelScanner = new();
    private readonly IndexCacheStore _cacheStore = new();
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly object _snapshotLock = new();

    private StringInternPool _internPool = new();
    private FileEntry[] _entries = [];
    private CancellationTokenSource? _scanCts;
    private HashSet<string> _excludedDirs = new(StringComparer.OrdinalIgnoreCase);

    public HybridIndexService()
    {
        IsAdministrator = CheckIsAdministrator();
    }

    public bool IsAdministrator { get; }
    public IndexMode CurrentMode { get; private set; } = IndexMode.None;
    public bool IsIndexing { get; private set; }
    public int TotalCount => Volatile.Read(ref _entries).Length;

    public event EventHandler<IndexStatusEventArgs>? StatusChanged;

    public FileEntry[] GetSnapshot() => Volatile.Read(ref _entries);

    public static IReadOnlyList<string> GetAvailableDrives()
    {
        var drives = new List<string>();
        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            if (drive.IsReady && (drive.DriveType == DriveType.Fixed || drive.DriveType == DriveType.Removable))
            {
                drives.Add(drive.RootDirectory.FullName);
            }
        }

        return drives;
    }

    public Task StartAsync(IEnumerable<string>? excludedDirectories = null)
    {
        _excludedDirs = excludedDirectories != null
            ? new HashSet<string>(excludedDirectories, StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        return RefreshIndexAsync(loadCacheFirst: true);
    }

    public async Task RefreshIndexAsync(bool loadCacheFirst = false)
    {
        _scanCts?.Cancel();
        _scanCts?.Dispose();
        _scanCts = new CancellationTokenSource();
        CancellationToken ct = _scanCts.Token;

        IsIndexing = true;

        IReadOnlyList<DriveInfo> drives = DriveInfo.GetDrives()
            .Where(d => d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable))
            .ToList();

        // Muat cache terlebih dahulu agar pengguna bisa langsung mencari tanpa menunggu scan penuh
        if (loadCacheFirst)
        {
            try
            {
                var cachePool = new StringInternPool();
                List<FileEntry>? cached = await Task.Run(() => _cacheStore.Load(cachePool), ct);
                if (cached is { Count: > 0 })
                {
                    lock (_snapshotLock)
                    {
                        _internPool = cachePool;
                        Volatile.Write(ref _entries, cached.ToArray());
                    }

                    CurrentMode = IndexMode.Cache;

                    // Lewati pemindaian ulang penuh bila cache masih segar agar tidak membebani CPU saat startup
                    string cachePath = IndexCacheStore.GetDefaultCachePath();
                    TimeSpan cacheAge = File.Exists(cachePath)
                        ? DateTime.UtcNow - File.GetLastWriteTimeUtc(cachePath)
                        : TimeSpan.MaxValue;
                    TimeSpan freshnessThreshold = IsAdministrator
                        ? TimeSpan.FromHours(2)
                        : TimeSpan.FromHours(12);

                    if (cacheAge >= TimeSpan.Zero && cacheAge < freshnessThreshold)
                    {
                        IsIndexing = false;
                        SetupWatchers(drives);
                        RaiseStatus(
                            IndexMode.Cache,
                            false,
                            cached.Count,
                            $"Cached index ready (updated {FormatCacheAge(cacheAge)}) — F5 to refresh");
                        return;
                    }

                    RaiseStatus(IndexMode.Cache, true, cached.Count, "Loaded from cache, refreshing drives...");
                }
            }
            catch
            {
                // Abaikan cache korup dan lanjutkan ke pemindaian langsung
            }
        }

        RaiseStatus(CurrentMode, true, TotalCount, "Indexing drives...");

        try
        {
            var freshPool = new StringInternPool();
            var allEntries = new List<FileEntry>(131072);
            bool usedMft = false;
            bool usedParallel = false;

            await Task.Run(() =>
            {
                int runningTotal = 0;
                foreach (DriveInfo drive in drives)
                {
                    ct.ThrowIfCancellationRequested();
                    string root = drive.RootDirectory.FullName;

                    var progress = new Progress<int>(count =>
                    {
                        // Pertahankan TotalCount sesuai snapshot aktif agar status bar konsisten
                        RaiseStatus(
                            CurrentMode,
                            true,
                            TotalCount,
                            $"Indexing {root} ({runningTotal + count:N0} scanned)...");
                    });

                    bool scannedWithMft = false;
                    if (IsAdministrator && string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            List<FileEntry> mftEntries = _mftScanner.ScanDrive(root, freshPool, _excludedDirs, progress, ct);
                            allEntries.AddRange(mftEntries);
                            runningTotal += mftEntries.Count;
                            usedMft = true;
                            scannedWithMft = true;
                        }
                        catch (OperationCanceledException)
                        {
                            throw;
                        }
                        catch
                        {
                            // Fallback ke Parallel Scan jika jurnal USN tidak aktif atau akses gagal
                            scannedWithMft = false;
                        }
                    }

                    if (!scannedWithMft)
                    {
                        List<FileEntry> parEntries = _parallelScanner.ScanDirectory(root, freshPool, _excludedDirs, progress, ct);
                        allEntries.AddRange(parEntries);
                        runningTotal += parEntries.Count;
                        usedParallel = true;
                    }
                }
            }, ct);

            IndexMode finalMode = (usedMft, usedParallel) switch
            {
                (true, false) => IndexMode.NtfsMft,
                (true, true) => IndexMode.Hybrid,
                _ => IndexMode.StandardParallel
            };

            lock (_snapshotLock)
            {
                _internPool = freshPool;
                Volatile.Write(ref _entries, allEntries.ToArray());
            }

            CurrentMode = finalMode;
            IsIndexing = false;

            string modeLabel = finalMode switch
            {
                IndexMode.NtfsMft => "NTFS MFT Ready",
                IndexMode.Hybrid => "Hybrid MFT + Scan Ready",
                _ => "Standard Scan Ready"
            };

            RaiseStatus(finalMode, false, allEntries.Count, modeLabel);
            SetupWatchers(drives);

            // Simpan cache secara asinkron di background agar tidak memblokir UI
            FileEntry[] snapshotToSave = GetSnapshot();
            _ = Task.Run(() =>
            {
                try
                {
                    _cacheStore.Save(snapshotToSave);
                }
                catch
                {
                    // Abaikan kegagalan penulisan cache
                }
            });
        }
        catch (OperationCanceledException)
        {
            IsIndexing = false;
        }
        catch (Exception ex)
        {
            IsIndexing = false;
            RaiseStatus(CurrentMode, false, TotalCount, $"Indexing error: {ex.Message}");
        }
    }

    public void RemoveFromIndex(string fullPath)
    {
        lock (_snapshotLock)
        {
            FileEntry[] current = Volatile.Read(ref _entries);
            int idx = -1;
            for (int i = 0; i < current.Length; i++)
            {
                if (string.Equals(current[i].FullPath, fullPath, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }

            if (idx < 0)
            {
                return;
            }

            var updated = new FileEntry[current.Length - 1];
            if (idx > 0)
            {
                Array.Copy(current, 0, updated, 0, idx);
            }

            if (idx < current.Length - 1)
            {
                Array.Copy(current, idx + 1, updated, idx, current.Length - idx - 1);
            }

            Volatile.Write(ref _entries, updated);
        }

        RaiseStatus(CurrentMode, IsIndexing, TotalCount, "Index updated");
    }

    private void SetupWatchers(IReadOnlyList<DriveInfo> drives)
    {
        DisposeWatchers();

        foreach (DriveInfo drive in drives)
        {
            try
            {
                var watcher = new FileSystemWatcher(drive.RootDirectory.FullName)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
                    InternalBufferSize = 32768
                };

                watcher.Created += (_, e) => OnEntryCreated(e.FullPath);
                watcher.Deleted += (_, e) => RemoveFromIndex(e.FullPath);
                watcher.Renamed += (_, e) => OnEntryRenamed(e.OldFullPath, e.FullPath);
                watcher.EnableRaisingEvents = true;

                _watchers.Add(watcher);
            }
            catch
            {
                // Abaikan drive yang tidak mendukung FileSystemWatcher
            }
        }
    }

    private void OnEntryCreated(string fullPath)
    {
        try
        {
            string? parent = Path.GetDirectoryName(fullPath);
            string name = Path.GetFileName(fullPath);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(name))
            {
                return;
            }

            if (_excludedDirs.Contains(name))
            {
                return;
            }

            bool isDir = Directory.Exists(fullPath);
            long size = -1;
            long ticks = 0;

            if (isDir)
            {
                ticks = Directory.GetLastWriteTimeUtc(fullPath).Ticks;
            }
            else if (File.Exists(fullPath))
            {
                var fi = new FileInfo(fullPath);
                size = fi.Length;
                ticks = fi.LastWriteTimeUtc.Ticks;
            }
            else
            {
                return;
            }

            string ext = isDir ? string.Empty : _internPool.Intern(Path.GetExtension(name).ToLowerInvariant());
            var entry = new FileEntry(name, _internPool.Intern(parent), ext, isDir, size, ticks);

            lock (_snapshotLock)
            {
                FileEntry[] current = Volatile.Read(ref _entries);
                var updated = new FileEntry[current.Length + 1];
                Array.Copy(current, updated, current.Length);
                updated[^1] = entry;
                Volatile.Write(ref _entries, updated);
            }
        }
        catch
        {
            // Abaikan file sementara yang langsung dihapus
        }
    }

    private void OnEntryRenamed(string oldPath, string newPath)
    {
        RemoveFromIndex(oldPath);
        OnEntryCreated(newPath);
    }

    private void RaiseStatus(IndexMode mode, bool isIndexing, int count, string message)
    {
        StatusChanged?.Invoke(this, new IndexStatusEventArgs(mode, isIndexing, count, message));
    }

    private void DisposeWatchers()
    {
        foreach (FileSystemWatcher watcher in _watchers)
        {
            watcher.EnableRaisingEvents = false;
            watcher.Dispose();
        }

        _watchers.Clear();
    }

    private static string FormatCacheAge(TimeSpan age)
    {
        if (age.TotalMinutes < 1)
        {
            return "just now";
        }

        if (age.TotalHours < 1)
        {
            return $"{(int)age.TotalMinutes}m ago";
        }

        return $"{(int)age.TotalHours}h ago";
    }

    private static bool CheckIsAdministrator()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public void Dispose()
    {
        _scanCts?.Cancel();
        _scanCts?.Dispose();
        DisposeWatchers();
    }
}
