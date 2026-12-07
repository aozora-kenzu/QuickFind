using System.Text;
using QuickFind.Core.Models;

namespace QuickFind.Core.Indexing;

/// <summary>
/// Menyimpan dan memuat indeks file dalam format biner kompak dengan tabel string direktori terdeduplikasi.
/// </summary>
public sealed class IndexCacheStore
{
    private const string MagicHeader = "QFIDX001";
    private const int FormatVersion = 1;
    private const string CacheFileName = "index.qfcache";

    public static string GetDefaultCachePath()
    {
        return Path.Combine(SettingsStore.ResolveDataDirectory(), CacheFileName);
    }

    public void Save(IReadOnlyList<FileEntry> entries, string? cachePath = null)
    {
        string path = cachePath ?? GetDefaultCachePath();
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        // Bangun tabel string unik untuk ParentPath agar ukuran file cache sangat kecil
        var pathToId = new Dictionary<string, int>(StringComparer.Ordinal);
        var uniquePaths = new List<string>();

        foreach (FileEntry entry in entries)
        {
            if (!pathToId.ContainsKey(entry.ParentPath))
            {
                pathToId[entry.ParentPath] = uniquePaths.Count;
                uniquePaths.Add(entry.ParentPath);
            }
        }

        string tempPath = path + ".tmp";
        using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
        using (var writer = new BinaryWriter(fs, Encoding.UTF8, leaveOpen: false))
        {
            writer.Write(Encoding.ASCII.GetBytes(MagicHeader));
            writer.Write(FormatVersion);

            writer.Write(uniquePaths.Count);
            foreach (string parentPath in uniquePaths)
            {
                writer.Write(parentPath);
            }

            writer.Write(entries.Count);
            foreach (FileEntry entry in entries)
            {
                writer.Write(entry.Name);
                writer.Write(pathToId[entry.ParentPath]);
                writer.Write(entry.Extension);
                writer.Write(entry.IsDirectory);
                writer.Write(entry.Size);
                writer.Write(entry.ModifiedTicks);
            }
        }

        File.Move(tempPath, path, overwrite: true);
    }

    public List<FileEntry>? Load(StringInternPool internPool, string? cachePath = null)
    {
        string path = cachePath ?? GetDefaultCachePath();
        if (!File.Exists(path))
        {
            return null;
        }

        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
        using var reader = new BinaryReader(fs, Encoding.UTF8, leaveOpen: false);

        byte[] magic = reader.ReadBytes(8);
        if (magic.Length != 8 || Encoding.ASCII.GetString(magic) != MagicHeader)
        {
            return null;
        }

        int version = reader.ReadInt32();
        if (version != FormatVersion)
        {
            return null;
        }

        int pathCount = reader.ReadInt32();
        var parentPaths = new string[pathCount];
        for (int i = 0; i < pathCount; i++)
        {
            parentPaths[i] = internPool.Intern(reader.ReadString());
        }

        int entryCount = reader.ReadInt32();
        var entries = new List<FileEntry>(entryCount);
        for (int i = 0; i < entryCount; i++)
        {
            string name = reader.ReadString();
            int parentIndex = reader.ReadInt32();
            string ext = internPool.Intern(reader.ReadString());
            bool isDir = reader.ReadBoolean();
            long size = reader.ReadInt64();
            long ticks = reader.ReadInt64();

            string parentPath = (uint)parentIndex < (uint)parentPaths.Length
                ? parentPaths[parentIndex]
                : string.Empty;

            entries.Add(new FileEntry(name, parentPath, ext, isDir, size, ticks));
        }

        return entries;
    }
}
