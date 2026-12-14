using QuickFind.Core.Services;
using Xunit;

namespace QuickFind.Core.Tests;

/// <summary>
/// Pengujian unit untuk parsing rilis GitHub, checksum SHA-256, dan perbandingan versi semantik GitHubUpdateService.
/// </summary>
public sealed class GitHubUpdateServiceTests
{
    [Fact]
    public void IsNewerVersion_ComparesSemanticVersionsAccurately()
    {
        Assert.True(GitHubUpdateService.IsNewerVersion("v1.0.1", "v1.0.0"));
        Assert.True(GitHubUpdateService.IsNewerVersion("1.2.0", "1.0.9"));
        Assert.True(GitHubUpdateService.IsNewerVersion("v2.0.0-beta", "v1.0.0"));
        Assert.True(GitHubUpdateService.IsNewerVersion("v1.0.0", "v1.0.0-rc1"));

        Assert.False(GitHubUpdateService.IsNewerVersion("v1.0.0", "v1.0.0"));
        Assert.False(GitHubUpdateService.IsNewerVersion("v0.9.9", "v1.0.0"));
    }

    [Fact]
    public void ParseReleaseJson_ExtractsExeAssetAndPairedSha256()
    {
        const string sampleJson = """
        {
          "tag_name": "v1.2.0",
          "html_url": "https://example.invalid/releases/tag/v1.2.0",
          "assets": [
            {
              "name": "QuickFind.exe.sha256",
              "browser_download_url": "https://example.invalid/releases/download/v1.2.0/QuickFind.exe.sha256"
            },
            {
              "name": "QuickFind.exe",
              "browser_download_url": "https://example.invalid/releases/download/v1.2.0/QuickFind.exe"
            }
          ]
        }
        """;

        UpdateCheckResult result = GitHubUpdateService.ParseReleaseJson(sampleJson, "v1.0.0", "12:00:00");

        Assert.True(result.Success);
        Assert.True(result.UpdateAvailable);
        Assert.Equal("v1.2.0", result.LatestVersion);
        Assert.Equal("QuickFind.exe", result.AssetName);
        Assert.Equal("https://example.invalid/releases/download/v1.2.0/QuickFind.exe", result.DownloadUrl);
        Assert.Equal("https://example.invalid/releases/download/v1.2.0/QuickFind.exe.sha256", result.ChecksumUrl);
    }

    [Fact]
    public void ParseReleaseJson_ReportsUpToDateWhenVersionMatches()
    {
        const string sampleJson = """
        {
          "tag_name": "v1.0.0",
          "html_url": "https://example.invalid/releases/tag/v1.0.0",
          "assets": []
        }
        """;

        UpdateCheckResult result = GitHubUpdateService.ParseReleaseJson(sampleJson, "1.0.0", "12:00:00");

        Assert.True(result.Success);
        Assert.False(result.UpdateAvailable);
        Assert.Contains("up to date", result.StatusMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ParseExpectedSha256_ValidatesHexFormat()
    {
        string validHash = new string('a', 64);
        Assert.Equal(validHash, GitHubUpdateService.ParseExpectedSha256($"{validHash}  QuickFind.exe\r\n"));
        Assert.Null(GitHubUpdateService.ParseExpectedSha256("not-a-valid-hash  QuickFind.exe"));
        Assert.Null(GitHubUpdateService.ParseExpectedSha256(string.Empty));
    }
}
