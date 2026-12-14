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
/// Argumen pesan log dari layanan indexing untuk panel Live Logs.
/// </summary>
public sealed record IndexLogEventArgs(string Level, string Message);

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
    public event EventHandler<IndexLogEventArgs>? LogEmitted;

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

    /// <summary>
    /// Memuat snapshot langsung untuk keperluan pengujian unit tanpa memindai disk nyata.
    /// </summary>
    public void LoadSnapshot(IEnumerable<FileEntry> entries, IEnumerable<string>? excludedDirectories = null)
    {
        lock (_snapshotLock)
        {
            _excludedDirs = BuildExcludedSet(excludedDirectories);
            _internPool = new StringInternPool();
            var list = new List<FileEntry>();
            foreach (FileEntry entry in entries)
            {
                list.Add(new FileEntry(
                    entry.Name,
                    _internPool.Intern(NormalizeDirectoryPath(entry.ParentPath)),
                    _internPool.Intern(entry.Extension),
                    entry.IsDirectory,
                    entry.Size,
                    entry.ModifiedTicks));
            }

            Volatile.Write(ref _entries, list.ToArray());
        }
    }

    public Task StartAsync(IEnumerable<string>? excludedDirectories = null)
    {
        _excludedDirs = BuildExcludedSet(excludedDirectories);
        EmitLog("INFO", $"Starting index service (Admin: {IsAdministrator}, Excluded: {_excludedDirs.Count})");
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
                        string msg = $"Cached index ready (updated {FormatCacheAge(cacheAge)}) - F5 to refresh";
                        EmitLog("OK", $"Loaded {cached.Count:N0} cached entries ({FormatCacheAge(cacheAge)}).");
                        RaiseStatus(IndexMode.Cache, false, cached.Count, msg);
                        return;
                    }

                    EmitLog("INFO", $"Loaded {cached.Count:N0} cached entries; starting background refresh.");
                    RaiseStatus(IndexMode.Cache, true, cached.Count, "Loaded from cache, refreshing drives...");
                }
            }
            catch (Exception ex)
            {
                EmitLog("WARN", $"Failed to load cache, falling back to full scan: {ex.Message}");
            }
        }

        RaiseStatus(CurrentMode, true, TotalCount, "Indexing drives...");
        EmitLog("INFO", $"Scanning {drives.Count} drive(s): {string.Join(", ", drives.Select(d => d.RootDirectory.FullName))}");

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
                            EmitLog("OK", $"NTFS MFT scan completed for {root}: {mftEntries.Count:N0} items.");
                        }
                        catch (OperationCanceledException)
                        {
                            throw;
                        }
                        catch (Exception ex)
                        {
                            // Fallback ke Parallel Scan jika jurnal USN tidak aktif atau akses gagal
                            scannedWithMft = false;
                            EmitLog("WARN", $"NTFS MFT fallback to parallel scan on {root}: {ex.Message}");
                        }
                    }

                    if (!scannedWithMft)
                    {
                        List<FileEntry> parEntries = _parallelScanner.ScanDirectory(root, freshPool, _excludedDirs, progress, ct);
                        allEntries.AddRange(parEntries);
                        runningTotal += parEntries.Count;
                        usedParallel = true;
                        EmitLog("OK", $"Parallel scan completed for {root}: {parEntries.Count:N0} items.");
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

            EmitLog("OK", $"{modeLabel}: {allEntries.Count:N0} total items indexed.");
            RaiseStatus(finalMode, false, allEntries.Count, modeLabel);
            SetupWatchers(drives);

            // Simpan cache secara asinkron di background agar tidak memblokir UI
            FileEntry[] snapshotToSave = GetSnapshot();
            _ = Task.Run(() =>
            {
                try
                {
                    _cacheStore.Save(snapshotToSave);
                    EmitLog("INFO", $"Saved binary index cache ({snapshotToSave.Length:N0} items).");
                }
                catch (Exception ex)
                {
                    EmitLog("WARN", $"Failed to save binary index cache: {ex.Message}");
                }
            });
        }
        catch (OperationCanceledException)
        {
            IsIndexing = false;
            EmitLog("INFO", "Index refresh cancelled.");
        }
        catch (Exception ex)
        {
            IsIndexing = false;
            EmitLog("ERROR", $"Indexing error: {ex.Message}");
            RaiseStatus(CurrentMode, false, TotalCount, $"Indexing error: {ex.Message}");
        }
    }

    /// <summary>
    /// Memeriksa apakah path atau direktori induk mana pun termasuk dalam daftar direktori yang dikecualikan.
    /// </summary>
    public bool IsPathExcluded(string fullPath, bool isDirectory)
    {
        if (string.IsNullOrWhiteSpace(fullPath) || _excludedDirs.Count == 0)
        {
            return false;
        }

        string normalized = NormalizeEntryPath(fullPath);
        if (string.IsNullOrEmpty(normalized))
        {
            return false;
        }

        string? parent = Path.GetDirectoryName(normalized);
        string name = Path.GetFileName(normalized);

        if (isDirectory && !string.IsNullOrEmpty(name) && _excludedDirs.Contains(name))
        {
            return true;
        }

        // Periksa setiap segmen direktori induk sampai ke root drive
        string? cursor = parent;
        while (!string.IsNullOrEmpty(cursor))
        {
            string segment = Path.GetFileName(cursor.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrEmpty(segment))
            {
                break;
            }

            if (_excludedDirs.Contains(segment))
            {
                return true;
            }

            string? next = Path.GetDirectoryName(cursor);
            if (string.IsNullOrEmpty(next) || string.Equals(next, cursor, StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            cursor = next;
        }

        return false;
    }

    /// <summary>
    /// Menghapus entri path yang persis sama sekaligus seluruh file dan subfolder di bawahnya.
    /// </summary>
    public void RemoveFromIndex(string fullPath)
    {
        string normalizedTarget = NormalizeEntryPath(fullPath);
        if (string.IsNullOrEmpty(normalizedTarget))
        {
            return;
        }

        string targetParent = NormalizeDirectoryPath(Path.GetDirectoryName(normalizedTarget));
        string targetName = Path.GetFileName(normalizedTarget);
        string descendantPrefix = AppendSeparator(normalizedTarget);

        int removedCount = 0;

        lock (_snapshotLock)
        {
            FileEntry[] current = Volatile.Read(ref _entries);
            var kept = new List<FileEntry>(current.Length);

            for (int i = 0; i < current.Length; i++)
            {
                FileEntry item = current[i];
                if (IsSameEntryOrDescendant(item, normalizedTarget, descendantPrefix, targetParent, targetName))
                {
                    removedCount++;
                    continue;
                }

                kept.Add(item);
            }

            if (removedCount == 0)
            {
                return;
            }

            Volatile.Write(ref _entries, kept.ToArray());
        }

        RaiseStatus(CurrentMode, IsIndexing, TotalCount, "Index updated");
    }

    /// <summary>
    /// Menambahkan atau memperbarui entri baru dengan validasi pengecualian direktori induk.
    /// </summary>
    public void ApplyCreatedPath(string fullPath)
    {
        try
        {
            string normalized = NormalizeEntryPath(fullPath);
            string? parentRaw = Path.GetDirectoryName(normalized);
            string name = Path.GetFileName(normalized);
            if (string.IsNullOrEmpty(parentRaw) || string.IsNullOrEmpty(name))
            {
                return;
            }

            bool isDir = Directory.Exists(normalized);
            if (IsPathExcluded(normalized, isDir))
            {
                return;
            }

            long size = -1;
            long ticks = 0;

            if (isDir)
            {
                ticks = Directory.GetLastWriteTimeUtc(normalized).Ticks;
            }
            else if (File.Exists(normalized))
            {
                var fi = new FileInfo(normalized);
                size = fi.Length;
                ticks = fi.LastWriteTimeUtc.Ticks;
            }
            else
            {
                return;
            }

            string normalizedParent = NormalizeDirectoryPath(parentRaw);
            AddOrReplaceEntry(name, normalizedParent, isDir, size, ticks);
        }
        catch
        {
            // Abaikan file sementara yang langsung dihapus
        }
    }

    /// <summary>
    /// Menangani rename atau pemindahan file/folder beserta pembaruan path seluruh entri anak.
    /// </summary>
    public void ApplyRenamedPath(string oldPath, string newPath)
    {
        string oldNorm = NormalizeEntryPath(oldPath);
        string newNorm = NormalizeEntryPath(newPath);
        if (string.IsNullOrEmpty(oldNorm) || string.IsNullOrEmpty(newNorm))
        {
            return;
        }

        string oldParent = NormalizeDirectoryPath(Path.GetDirectoryName(oldNorm));
        string oldName = Path.GetFileName(oldNorm);
        string oldPrefix = AppendSeparator(oldNorm);

        string newParentRaw = Path.GetDirectoryName(newNorm) ?? string.Empty;
        string newParent = NormalizeDirectoryPath(newParentRaw);
        string newName = Path.GetFileName(newNorm);

        if (string.IsNullOrEmpty(newParent) || string.IsNullOrEmpty(newName))
        {
            RemoveFromIndex(oldNorm);
            return;
        }

        bool existsAsDir = Directory.Exists(newNorm);
        bool existsAsFile = !existsAsDir && File.Exists(newNorm);

        bool targetIsDir = existsAsDir;
        if (!existsAsDir && !existsAsFile)
        {
            // Saat pengujian in-memory tanpa file di disk, deteksi status direktori dari snapshot lama
            FileEntry[] probe = Volatile.Read(ref _entries);
            for (int i = 0; i < probe.Length; i++)
            {
                if (IsExactMatch(probe[i], oldParent, oldName))
                {
                    targetIsDir = probe[i].IsDirectory;
                    break;
                }
            }
        }

        // Jika lokasi/nama tujuan termasuk direktori yang dikecualikan, buang seluruh subpohon lama
        if (IsPathExcluded(newNorm, targetIsDir))
        {
            RemoveFromIndex(oldNorm);
            return;
        }

        string newPrefix = AppendSeparator(newNorm);
        bool foundOldEntry = false;
        bool updatedAnything = false;

        lock (_snapshotLock)
        {
            FileEntry[] current = Volatile.Read(ref _entries);
            var updatedList = new List<FileEntry>(current.Length + 1);

            string internedNewParent = _internPool.Intern(newParent);

            for (int i = 0; i < current.Length; i++)
            {
                FileEntry item = current[i];

                // Hindari entri duplikat jika tujuan sudah ada di indeks
                if (IsExactMatch(item, newParent, newName) &&
                    !IsExactMatch(item, oldParent, oldName))
                {
                    continue;
                }

                if (IsExactMatch(item, oldParent, oldName))
                {
                    foundOldEntry = true;
                    updatedAnything = true;

                    bool isDir = existsAsDir || (!existsAsFile && item.IsDirectory);
                    long size = item.Size;
                    long ticks = item.ModifiedTicks;
                    TryRefreshMetadata(newNorm, isDir, ref size, ref ticks);

                    string ext = isDir
                        ? string.Empty
                        : _internPool.Intern(Path.GetExtension(newName).ToLowerInvariant());

                    updatedList.Add(new FileEntry(newName, internedNewParent, ext, isDir, size, ticks));
                    continue;
                }

                if (string.Equals(item.ParentPath, oldNorm, StringComparison.OrdinalIgnoreCase))
                {
                    updatedAnything = true;
                    string rebasedParent = _internPool.Intern(newNorm);
                    updatedList.Add(new FileEntry(
                        item.Name,
                        rebasedParent,
                        item.Extension,
                        item.IsDirectory,
                        item.Size,
                        item.ModifiedTicks));
                    continue;
                }

                if (item.ParentPath.StartsWith(oldPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    updatedAnything = true;
                    string suffix = item.ParentPath[oldPrefix.Length..];
                    string rebasedParent = _internPool.Intern(newPrefix + suffix);
                    updatedList.Add(new FileEntry(
                        item.Name,
                        rebasedParent,
                        item.Extension,
                        item.IsDirectory,
                        item.Size,
                        item.ModifiedTicks));
                    continue;
                }

                updatedList.Add(item);
            }

            if (updatedAnything)
            {
                Volatile.Write(ref _entries, updatedList.ToArray());
            }
        }

        if (!foundOldEntry && (existsAsDir || existsAsFile))
        {
            // Entri baru dipindahkan keluar dari folder yang sebelumnya dikecualikan
            ApplyCreatedPath(newNorm);
            if (existsAsDir)
            {
                IndexDirectoryChildren(newNorm);
            }
        }
        else if (updatedAnything)
        {
            RaiseStatus(CurrentMode, IsIndexing, TotalCount, "Index updated");
        }
    }

    private void IndexDirectoryChildren(string directoryPath)
    {
        try
        {
            var tempPool = new StringInternPool();
            List<FileEntry> scanned = _parallelScanner.ScanDirectory(
                directoryPath,
                tempPool,
                _excludedDirs,
                progress: null,
                CancellationToken.None);

            if (scanned.Count == 0)
            {
                return;
            }

            lock (_snapshotLock)
            {
                FileEntry[] current = Volatile.Read(ref _entries);
                var existingKeys = new HashSet<string>(current.Length, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < current.Length; i++)
                {
                    existingKeys.Add(current[i].FullPath);
                }

                var additions = new List<FileEntry>(scanned.Count);
                foreach (FileEntry item in scanned)
                {
                    string normalizedParent = NormalizeDirectoryPath(item.ParentPath);
                    string full = Path.Combine(normalizedParent, item.Name);
                    if (existingKeys.Add(full))
                    {
                        additions.Add(new FileEntry(
                            item.Name,
                            _internPool.Intern(normalizedParent),
                            _internPool.Intern(item.Extension),
                            item.IsDirectory,
                            item.Size,
                            item.ModifiedTicks));
                    }
                }

                if (additions.Count > 0)
                {
                    var combined = new FileEntry[current.Length + additions.Count];
                    Array.Copy(current, combined, current.Length);
                    additions.CopyTo(combined, current.Length);
                    Volatile.Write(ref _entries, combined);
                }
            }

            RaiseStatus(CurrentMode, IsIndexing, TotalCount, "Index updated");
        }
        catch
        {
            // Abaikan error saat folder tujuan terkunci atau sudah dihapus
        }
    }

    private void AddOrReplaceEntry(string name, string normalizedParent, bool isDir, long size, long ticks)
    {
        string ext = isDir ? string.Empty : _internPool.Intern(Path.GetExtension(name).ToLowerInvariant());
        string internedParent = _internPool.Intern(normalizedParent);
        var entry = new FileEntry(name, internedParent, ext, isDir, size, ticks);

        lock (_snapshotLock)
        {
            FileEntry[] current = Volatile.Read(ref _entries);
            for (int i = 0; i < current.Length; i++)
            {
                if (IsExactMatch(current[i], normalizedParent, name))
                {
                    var replaced = new FileEntry[current.Length];
                    Array.Copy(current, replaced, current.Length);
                    replaced[i] = entry;
                    Volatile.Write(ref _entries, replaced);
                    goto notify;
                }
            }

            var updated = new FileEntry[current.Length + 1];
            Array.Copy(current, updated, current.Length);
            updated[^1] = entry;
            Volatile.Write(ref _entries, updated);
        }

    notify:
        RaiseStatus(CurrentMode, IsIndexing, TotalCount, "Index updated");
    }

    private void SetupWatchers(IReadOnlyList<DriveInfo> drives)
    {
        DisposeWatchers();

        int attached = 0;
        foreach (DriveInfo drive in drives)
        {
            try
            {
                var watcher = new FileSystemWatcher(drive.RootDirectory.FullName)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName,
                    InternalBufferSize = 65536
                };

                watcher.Created += (_, e) => ApplyCreatedPath(e.FullPath);
                watcher.Deleted += (_, e) => RemoveFromIndex(e.FullPath);
                watcher.Renamed += (_, e) => ApplyRenamedPath(e.OldFullPath, e.FullPath);
                watcher.EnableRaisingEvents = true;

                _watchers.Add(watcher);
                attached++;
            }
            catch
            {
                // Abaikan drive yang tidak mendukung FileSystemWatcher
            }
        }

        EmitLog("INFO", $"FileSystemWatcher active on {attached} drive(s).");
    }

    private static void TryRefreshMetadata(string fullPath, bool isDir, ref long size, ref long ticks)
    {
        try
        {
            if (isDir && Directory.Exists(fullPath))
            {
                size = -1;
                ticks = Directory.GetLastWriteTimeUtc(fullPath).Ticks;
            }
            else if (!isDir && File.Exists(fullPath))
            {
                var fi = new FileInfo(fullPath);
                size = fi.Length;
                ticks = fi.LastWriteTimeUtc.Ticks;
            }
        }
        catch
        {
            // Pertahankan metadata sebelumnya jika file sedang terkunci
        }
    }

    private static bool IsSameEntryOrDescendant(
        FileEntry item,
        string normalizedTarget,
        string descendantPrefix,
        string targetParent,
        string targetName)
    {
        if (string.Equals(item.ParentPath, normalizedTarget, StringComparison.OrdinalIgnoreCase) ||
            item.ParentPath.StartsWith(descendantPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return IsExactMatch(item, targetParent, targetName);
    }

    private static bool IsExactMatch(FileEntry item, string normalizedParent, string name)
    {
        return string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(NormalizeDirectoryPath(item.ParentPath), normalizedParent, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeEntryPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        string trimmed = path.Trim().Replace('/', '\\');
        if (trimmed.Length == 3 && trimmed[1] == ':' && trimmed[2] == '\\')
        {
            return trimmed;
        }

        return trimmed.TrimEnd('\\');
    }

    private static string NormalizeDirectoryPath(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir))
        {
            return string.Empty;
        }

        string normalized = dir.Trim().Replace('/', '\\');
        if (normalized.Length == 2 && normalized[1] == ':')
        {
            return normalized + "\\";
        }

        if (normalized.Length == 3 && normalized[1] == ':' && normalized[2] == '\\')
        {
            return normalized;
        }

        return normalized.TrimEnd('\\');
    }

    private static string AppendSeparator(string normalizedPath)
    {
        return normalizedPath.EndsWith('\\') ? normalizedPath : normalizedPath + "\\";
    }

    private static HashSet<string> BuildExcludedSet(IEnumerable<string>? excludedDirectories)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (excludedDirectories == null)
        {
            return set;
        }

        foreach (string item in excludedDirectories)
        {
            string trimmed = item.Trim().Trim('\\', '/');
            if (!string.IsNullOrEmpty(trimmed))
            {
                set.Add(trimmed);
            }
        }

        return set;
    }

    private void RaiseStatus(IndexMode mode, bool isIndexing, int count, string message)
    {
        StatusChanged?.Invoke(this, new IndexStatusEventArgs(mode, isIndexing, count, message));
    }

    private void EmitLog(string level, string message)
    {
        LogEmitted?.Invoke(this, new IndexLogEventArgs(level, message));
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
