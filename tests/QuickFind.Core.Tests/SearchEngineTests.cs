using QuickFind.Core.Models;
using QuickFind.Core.Search;
using Xunit;

namespace QuickFind.Core.Tests;

/// <summary>
/// Pengujian unit untuk SearchEngine dan SearchQueryParser.
/// </summary>
public sealed class SearchEngineTests
{
    private static FileEntry[] CreateSampleEntries()
    {
        long todayTicks = DateTime.UtcNow.Ticks;
        long oldTicks = DateTime.UtcNow.AddDays(-60).Ticks;

        return
        [
            new FileEntry("Report_2026_Final.pdf", @"C:\Users\Dev\Documents", ".pdf", false, 5_000_000, todayTicks),
            new FileEntry("report_01.pdf", @"C:\Users\Dev\Documents\Archive", ".pdf", false, 200_000, oldTicks),
            new FileEntry("Program.cs", @"C:\Projects\QuickFind\src", ".cs", false, 12_000, todayTicks),
            new FileEntry("BannerHero.png", @"D:\Assets\Images", ".png", false, 2_500_000, todayTicks),
            new FileEntry("QuickFind", @"C:\Projects", string.Empty, true, -1, todayTicks),
            new FileEntry("backup.7z", @"D:\Backups", ".7z", false, 150_000_000, oldTicks)
        ];
    }

    [Fact]
    public void MultiTermSearch_MatchesCaseInsensitiveByDefault()
    {
        var engine = new SearchEngine();
        FileEntry[] entries = CreateSampleEntries();

        SearchResult result = engine.Search(entries, new SearchQuery { RawText = "report 2026" });

        Assert.Null(result.ErrorMessage);
        Assert.Equal(1, result.TotalMatches);
        Assert.Equal("Report_2026_Final.pdf", result.Items[0].Name);
    }

    [Fact]
    public void CaseSensitiveSearch_RespectsExactCasing()
    {
        var engine = new SearchEngine();
        FileEntry[] entries = CreateSampleEntries();

        SearchResult sensitive = engine.Search(entries, new SearchQuery
        {
            RawText = "Report",
            CaseSensitive = true
        });

        Assert.Equal(1, sensitive.TotalMatches);
        Assert.Equal("Report_2026_Final.pdf", sensitive.Items[0].Name);
    }

    [Fact]
    public void WildcardSearch_MatchesStarAndQuestionMark()
    {
        var engine = new SearchEngine();
        FileEntry[] entries = CreateSampleEntries();

        SearchResult result = engine.Search(entries, new SearchQuery { RawText = "report_??.pdf" });

        Assert.Equal(1, result.TotalMatches);
        Assert.Equal("report_01.pdf", result.Items[0].Name);
    }

    [Fact]
    public void RegexSearch_ValidAndInvalidPatternsHandledSafely()
    {
        var engine = new SearchEngine();
        FileEntry[] entries = CreateSampleEntries();

        SearchResult valid = engine.Search(entries, new SearchQuery
        {
            RawText = @"^Report_\d{4}_",
            UseRegex = true
        });
        Assert.Null(valid.ErrorMessage);
        Assert.Equal(1, valid.TotalMatches);

        SearchResult invalid = engine.Search(entries, new SearchQuery
        {
            RawText = "[unclosed(",
            UseRegex = true
        });
        Assert.NotNull(invalid.ErrorMessage);
        Assert.Empty(invalid.Items);
    }

    [Fact]
    public void FullPathSearch_MatchesParentDirectorySegments()
    {
        var engine = new SearchEngine();
        FileEntry[] entries = CreateSampleEntries();

        SearchResult nameOnly = engine.Search(entries, new SearchQuery
        {
            RawText = "Archive",
            MatchFullPath = false
        });
        Assert.Equal(0, nameOnly.TotalMatches);

        SearchResult fullPath = engine.Search(entries, new SearchQuery
        {
            RawText = "Archive",
            MatchFullPath = true
        });
        Assert.Equal(1, fullPath.TotalMatches);
        Assert.Equal("report_01.pdf", fullPath.Items[0].Name);
    }

    [Fact]
    public void InlineOperators_FilterExtensionTypeSizeAndDate()
    {
        var engine = new SearchEngine();
        FileEntry[] entries = CreateSampleEntries();

        SearchResult extAndSize = engine.Search(entries, new SearchQuery { RawText = "ext:pdf size:>1mb dm:today" });
        Assert.Equal(1, extAndSize.TotalMatches);
        Assert.Equal("Report_2026_Final.pdf", extAndSize.Items[0].Name);

        SearchResult foldersOnly = engine.Search(entries, new SearchQuery { RawText = "type:folder" });
        Assert.Equal(1, foldersOnly.TotalMatches);
        Assert.Equal("QuickFind", foldersOnly.Items[0].Name);
    }

    [Fact]
    public void CategorySizeAndDriveFilters_WorkTogether()
    {
        var engine = new SearchEngine();
        FileEntry[] entries = CreateSampleEntries();

        SearchResult archives = engine.Search(entries, new SearchQuery
        {
            Category = FileCategory.Archives,
            SizeFilter = SizeFilterOption.Over100MB,
            DriveFilter = @"D:\"
        });

        Assert.Equal(1, archives.TotalMatches);
        Assert.Equal("backup.7z", archives.Items[0].Name);
    }

    [Fact]
    public void ScopeFolder_MatchesExactSubtreeWithoutFalsePrefixMatch()
    {
        var engine = new SearchEngine();
        long ticks = DateTime.UtcNow.Ticks;
        FileEntry[] entries =
        [
            new("index.php", @"C:\laragon6\www\app", ".php", false, 100, ticks),
            new("config.php", @"C:\laragon6\www\app\sub", ".php", false, 200, ticks),
            new("other.php", @"C:\laragon6\www2\app", ".php", false, 300, ticks)
        ];

        SearchResult result = engine.Search(entries, new SearchQuery
        {
            RawText = "*.php",
            ScopeFolder = @"C:\laragon6\www\"
        });

        Assert.Equal(2, result.TotalMatches);
        Assert.DoesNotContain(result.Items, item => item.Name == "other.php");
    }

    [Fact]
    public void InlineInOperator_SupportsQuotedAndUnquotedFolderPaths()
    {
        var engine = new SearchEngine();
        long ticks = DateTime.UtcNow.Ticks;
        FileEntry[] entries =
        [
            new("notes.txt", @"D:\My Projects\App One", ".txt", false, 50, ticks),
            new("readme.md", @"D:\My Projects\App One\docs", ".md", false, 80, ticks),
            new("notes.txt", @"D:\Other", ".txt", false, 50, ticks)
        ];

        SearchResult quoted = engine.Search(entries, new SearchQuery
        {
            RawText = "in:\"D:\\My Projects\\App One\" notes"
        });

        Assert.Equal(1, quoted.TotalMatches);
        Assert.Equal(@"D:\My Projects\App One", quoted.Items[0].ParentPath);

        SearchResult unquoted = engine.Search(entries, new SearchQuery
        {
            RawText = @"dir:D:\Other notes"
        });

        Assert.Equal(1, unquoted.TotalMatches);
        Assert.Equal(@"D:\Other", unquoted.Items[0].ParentPath);
    }
}
