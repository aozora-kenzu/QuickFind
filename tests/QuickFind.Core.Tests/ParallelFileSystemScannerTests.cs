using QuickFind.Core.Indexing;
using QuickFind.Core.Models;
using Xunit;

namespace QuickFind.Core.Tests;

/// <summary>
/// Pengujian pemindaian direktori bertingkat untuk ParallelFileSystemScanner.
/// </summary>
public sealed class ParallelFileSystemScannerTests
{
    [Fact]
    public void ScanDirectory_IndexesNestedFilesAndDirectoriesAccurately()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), $"quickfind_scan_test_{Guid.NewGuid():N}");
        string subA = Path.Combine(tempRoot, "FolderA");
        string subB = Path.Combine(tempRoot, "FolderB", "Deep");

        try
        {
            Directory.CreateDirectory(subA);
            Directory.CreateDirectory(subB);

            string file1 = Path.Combine(tempRoot, "root.txt");
            string file2 = Path.Combine(subA, "notes.md");
            string file3 = Path.Combine(subB, "app.json");

            File.WriteAllText(file1, "hello");
            File.WriteAllText(file2, "# markdown content");
            File.WriteAllText(file3, "{\"ok\":true}");

            var scanner = new ParallelFileSystemScanner();
            var pool = new StringInternPool();

            List<FileEntry> entries = scanner.ScanDirectory(
                tempRoot,
                pool,
                excludedDirs: null,
                progress: null,
                CancellationToken.None);

            // Harus mencakup 3 direktori (FolderA, FolderB, Deep) dan 3 file
            Assert.Equal(6, entries.Count);

            FileEntry? notes = entries.FirstOrDefault(e => e.Name == "notes.md");
            Assert.NotNull(notes);
            Assert.False(notes.IsDirectory);
            Assert.Equal(".md", notes.Extension);
            Assert.Equal(new FileInfo(file2).Length, notes.Size);

            FileEntry? deepDir = entries.FirstOrDefault(e => e.Name == "Deep");
            Assert.NotNull(deepDir);
            Assert.True(deepDir.IsDirectory);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }
}
