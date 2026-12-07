using System.Collections.Concurrent;
using System.IO.Enumeration;
using QuickFind.Core.Models;

namespace QuickFind.Core.Indexing;

/// <summary>
/// Pemindai sistem berkas paralel menggunakan FileSystemEnumerable untuk mode non-Admin atau drive non-NTFS.
/// </summary>
public sealed class ParallelFileSystemScanner
{
    /// <summary>
    /// Memindai seluruh file dan subdirektori di dalam rootPath secara paralel.
    /// </summary>
    public List<FileEntry> ScanDirectory(
        string rootPath,
        StringInternPool internPool,
        IReadOnlySet<string>? excludedDirs,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(rootPath))
        {
            return [];
        }

        var topDirs = new List<string>();
        var rootResults = new List<FileEntry>();
        int totalScanned = 0;

        // Kumpulkan entri tingkat pertama terlebih dahulu agar subdirektori dapat dipindai paralel
        try
        {
            var topEnumerable = new FileSystemEnumerable<FileEntry>(
                rootPath,
                (ref FileSystemEntry entry) =>
                {
                    string name = entry.FileName.ToString();
                    bool isDir = entry.IsDirectory;
                    string parent = internPool.Intern(entry.Directory.ToString());
                    string ext = isDir
                        ? string.Empty
                        : internPool.Intern(Path.GetExtension(name).ToLowerInvariant());

                    if (isDir && (entry.Attributes & FileAttributes.ReparsePoint) == 0 &&
                        (excludedDirs == null || !excludedDirs.Contains(name)))
                    {
                        topDirs.Add(entry.ToFullPath());
                    }

                    return new FileEntry(
                        name,
                        parent,
                        ext,
                        isDir,
                        isDir ? -1 : entry.Length,
                        entry.LastWriteTimeUtc.UtcTicks);
                },
                new EnumerationOptions
                {
                    IgnoreInaccessible = true,
                    RecurseSubdirectories = false,
                    AttributesToSkip = FileAttributes.System
                });

            foreach (FileEntry item in topEnumerable)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (item.IsDirectory && excludedDirs != null && excludedDirs.Contains(item.Name))
                {
                    continue;
                }

                rootResults.Add(item);
                totalScanned++;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            // Abaikan error akses pada level root
        }

        var bag = new ConcurrentBag<List<FileEntry>> { rootResults };

        Parallel.ForEach(
            topDirs,
            new ParallelOptions
            {
                CancellationToken = cancellationToken,
                // Batasi maksimal setengah jumlah core agar tidak membebani CPU sistem
                MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4)
            },
            subDir =>
            {
                ThreadPriority previousPriority = Thread.CurrentThread.Priority;
                var localList = new List<FileEntry>(1024);
                try
                {
                    Thread.CurrentThread.Priority = ThreadPriority.BelowNormal;
                    var enumerable = new FileSystemEnumerable<FileEntry>(
                        subDir,
                        (ref FileSystemEntry entry) =>
                        {
                            string name = entry.FileName.ToString();
                            bool isDir = entry.IsDirectory;
                            string parent = internPool.Intern(entry.Directory.ToString());
                            string ext = isDir
                                ? string.Empty
                                : internPool.Intern(Path.GetExtension(name).ToLowerInvariant());

                            return new FileEntry(
                                name,
                                parent,
                                ext,
                                isDir,
                                isDir ? -1 : entry.Length,
                                entry.LastWriteTimeUtc.UtcTicks);
                        },
                        new EnumerationOptions
                        {
                            IgnoreInaccessible = true,
                            RecurseSubdirectories = true,
                            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
                        })
                    {
                        ShouldRecursePredicate = (ref FileSystemEntry entry) =>
                        {
                            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                            {
                                return false;
                            }

                            if (excludedDirs != null && excludedDirs.Contains(entry.FileName.ToString()))
                            {
                                return false;
                            }

                            return true;
                        },
                        ShouldIncludePredicate = (ref FileSystemEntry entry) =>
                        {
                            if (entry.IsDirectory && excludedDirs != null &&
                                excludedDirs.Contains(entry.FileName.ToString()))
                            {
                                return false;
                            }

                            return true;
                        }
                    };

                    foreach (FileEntry item in enumerable)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        localList.Add(item);
                        int count = Interlocked.Increment(ref totalScanned);
                        if (count % 5000 == 0)
                        {
                            progress?.Report(count);
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    // Abaikan folder yang terkunci oleh sistem
                }
                finally
                {
                    Thread.CurrentThread.Priority = previousPriority;
                }

                if (localList.Count > 0)
                {
                    bag.Add(localList);
                }
            });

        int totalCount = 0;
        foreach (var list in bag)
        {
            totalCount += list.Count;
        }

        var merged = new List<FileEntry>(totalCount);
        foreach (var list in bag)
        {
            merged.AddRange(list);
        }

        return merged;
    }
}
