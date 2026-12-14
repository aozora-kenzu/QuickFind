using QuickFind.Core.Indexing;
using QuickFind.Core.Models;
using Xunit;

namespace QuickFind.Core.Tests;

/// <summary>
/// Pengujian unit untuk konsistensi penghapusan/rename subpohon dan pengecualian direktori induk di HybridIndexService.
/// </summary>
public sealed class HybridIndexServiceTests
{
    [Fact]
    public void RemoveFromIndex_RemovesFolderAndAllDescendantsWithoutTouchingSiblingPrefix()
    {
        using var service = new HybridIndexService();
        service.LoadSnapshot(
        [
            new FileEntry("Data", @"C:\Work", string.Empty, true),
            new FileEntry("report.txt", @"C:\Work\Data", ".txt", false, 128),
            new FileEntry("Sub", @"C:\Work\Data", string.Empty, true),
            new FileEntry("nested.cs", @"C:\Work\Data\Sub", ".cs", false, 256),
            new FileEntry("DataBackup", @"C:\Work", string.Empty, true),
            new FileEntry("keep.txt", @"C:\Work\DataBackup", ".txt", false, 64)
        ]);

        service.RemoveFromIndex(@"C:\Work\Data");

        FileEntry[] remaining = service.GetSnapshot();
        Assert.Equal(2, remaining.Length);
        Assert.Contains(remaining, e => e.FullPath.Equals(@"C:\Work\DataBackup", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(remaining, e => e.FullPath.Equals(@"C:\Work\DataBackup\keep.txt", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ApplyRenamedPath_UpdatesFolderAndAllDescendantParentPaths()
    {
        using var service = new HybridIndexService();
        service.LoadSnapshot(
        [
            new FileEntry("OldDir", @"C:\Projects", string.Empty, true),
            new FileEntry("readme.md", @"C:\Projects\OldDir", ".md", false, 512),
            new FileEntry("src", @"C:\Projects\OldDir", string.Empty, true),
            new FileEntry("App.cs", @"C:\Projects\OldDir\src", ".cs", false, 1024),
            new FileEntry("OldDirExtra", @"C:\Projects", string.Empty, true),
            new FileEntry("other.txt", @"C:\Projects\OldDirExtra", ".txt", false, 32)
        ]);

        service.ApplyRenamedPath(@"C:\Projects\OldDir", @"C:\Projects\NewDir");

        FileEntry[] snapshot = service.GetSnapshot();
        Assert.Equal(6, snapshot.Length);
        Assert.DoesNotContain(snapshot, e => e.FullPath.Equals(@"C:\Projects\OldDir", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(snapshot, e => e.FullPath.Equals(@"C:\Projects\NewDir", StringComparison.OrdinalIgnoreCase) && e.IsDirectory);
        Assert.Contains(snapshot, e => e.FullPath.Equals(@"C:\Projects\NewDir\readme.md", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(snapshot, e => e.FullPath.Equals(@"C:\Projects\NewDir\src", StringComparison.OrdinalIgnoreCase) && e.IsDirectory);
        Assert.Contains(snapshot, e => e.FullPath.Equals(@"C:\Projects\NewDir\src\App.cs", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(snapshot, e => e.FullPath.Equals(@"C:\Projects\OldDirExtra\other.txt", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ApplyRenamedPath_MovingIntoExcludedDirectoryRemovesEntireSubtree()
    {
        using var service = new HybridIndexService();
        service.LoadSnapshot(
            [
                new FileEntry("TempProj", @"C:\Work", string.Empty, true),
                new FileEntry("index.js", @"C:\Work\TempProj", ".js", false, 99),
                new FileEntry("stay.txt", @"C:\Work", ".txt", false, 10)
            ],
            ["$Recycle.Bin", "node_modules"]);

        service.ApplyRenamedPath(@"C:\Work\TempProj", @"C:\$Recycle.Bin\S-1-5-21\TempProj");

        FileEntry[] snapshot = service.GetSnapshot();
        Assert.Single(snapshot);
        Assert.Equal(@"C:\Work\stay.txt", snapshot[0].FullPath);
    }

    [Fact]
    public void IsPathExcluded_DetectsExcludedAncestorsAndDirectories()
    {
        using var service = new HybridIndexService();
        service.LoadSnapshot([], ["$Recycle.Bin", "node_modules", ".git"]);

        Assert.True(service.IsPathExcluded(@"C:\$Recycle.Bin", isDirectory: true));
        Assert.True(service.IsPathExcluded(@"C:\$Recycle.Bin\S-1-5-21\$R1234.txt", isDirectory: false));
        Assert.True(service.IsPathExcluded(@"D:\Code\App\node_modules\pkg\index.js", isDirectory: false));
        Assert.True(service.IsPathExcluded(@"D:\Code\App\.git\objects\ab\1234", isDirectory: false));

        Assert.False(service.IsPathExcluded(@"D:\Code\App\src\Program.cs", isDirectory: false));
        Assert.False(service.IsPathExcluded(@"D:\Code\App\node_modules_backup\notes.txt", isDirectory: false));
    }

    [Fact]
    public void ApplyCreatedPath_IgnoresFilesInsideExcludedAncestorAndIndexesAllowedFiles()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), $"quickfind_watcher_test_{Guid.NewGuid():N}");
        string excludedDir = Path.Combine(tempRoot, "node_modules", "pkg");
        string normalDir = Path.Combine(tempRoot, "src");

        Directory.CreateDirectory(excludedDir);
        Directory.CreateDirectory(normalDir);

        string excludedFile = Path.Combine(excludedDir, "ignored.js");
        string allowedFile = Path.Combine(normalDir, "main.cs");
        File.WriteAllText(excludedFile, "console.log(1);");
        File.WriteAllText(allowedFile, "class App {}");

        try
        {
            using var service = new HybridIndexService();
            service.LoadSnapshot([], ["node_modules"]);

            service.ApplyCreatedPath(excludedFile);
            service.ApplyCreatedPath(allowedFile);

            FileEntry[] snapshot = service.GetSnapshot();
            Assert.Single(snapshot);
            Assert.Equal(allowedFile, snapshot[0].FullPath);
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
