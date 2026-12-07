using QuickFind.Core.Indexing;
using QuickFind.Core.Models;
using Xunit;

namespace QuickFind.Core.Tests;

/// <summary>
/// Pengujian round-trip penyimpanan dan pemuatan cache biner IndexCacheStore.
/// </summary>
public sealed class IndexCacheStoreTests
{
    [Fact]
    public void SaveAndLoad_PreservesEntriesAndDeduplicatesParentPaths()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"quickfind_cache_test_{Guid.NewGuid():N}.qfcache");

        try
        {
            var store = new IndexCacheStore();
            var pool = new StringInternPool();

            string sharedDir = pool.Intern(@"C:\Work\Docs");
            long ticks = DateTime.UtcNow.Ticks;

            var input = new List<FileEntry>
            {
                new("alpha.txt", sharedDir, ".txt", false, 1024, ticks),
                new("beta.cs", sharedDir, ".cs", false, 2048, ticks),
                new("SubFolder", @"C:\Work", string.Empty, true, -1, ticks)
            };

            store.Save(input, tempFile);

            var loadPool = new StringInternPool();
            List<FileEntry>? loaded = store.Load(loadPool, tempFile);

            Assert.NotNull(loaded);
            Assert.Equal(input.Count, loaded.Count);

            for (int i = 0; i < input.Count; i++)
            {
                Assert.Equal(input[i].Name, loaded[i].Name);
                Assert.Equal(input[i].ParentPath, loaded[i].ParentPath);
                Assert.Equal(input[i].Extension, loaded[i].Extension);
                Assert.Equal(input[i].IsDirectory, loaded[i].IsDirectory);
                Assert.Equal(input[i].Size, loaded[i].Size);
                Assert.Equal(input[i].ModifiedTicks, loaded[i].ModifiedTicks);
            }

            // Pastikan ParentPath yang sama berbagi referensi string dari StringInternPool
            Assert.Same(loaded[0].ParentPath, loaded[1].ParentPath);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }
}
