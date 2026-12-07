using QuickFind.Core.Services;
using Xunit;

namespace QuickFind.Core.Tests;

/// <summary>
/// Pengujian unit untuk parsing rilis GitHub dan perbandingan versi semantik GitHubUpdateService.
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
    public void ParseReleaseJson_ExtractsExeAssetAndDetectsUpdate()
    {
        const string sampleJson = """
        {
          "tag_name": "v1.2.0",
          "html_url": "https://github.com/aozora-kenzu/QuickFind/releases/tag/v1.2.0",
          "assets": [
            {
              "name": "checksums.txt",
              "browser_download_url": "https://github.com/aozora-kenzu/QuickFind/releases/download/v1.2.0/checksums.txt"
            },
            {
              "name": "QuickFind.exe",
              "browser_download_url": "https://github.com/aozora-kenzu/QuickFind/releases/download/v1.2.0/QuickFind.exe"
            }
          ]
        }
        """;

        UpdateCheckResult result = GitHubUpdateService.ParseReleaseJson(sampleJson, "v1.0.0", "12:00:00");

        Assert.True(result.Success);
        Assert.True(result.UpdateAvailable);
        Assert.Equal("v1.2.0", result.LatestVersion);
        Assert.Equal("QuickFind.exe", result.AssetName);
        Assert.Equal("https://github.com/aozora-kenzu/QuickFind/releases/download/v1.2.0/QuickFind.exe", result.DownloadUrl);
    }

    [Fact]
    public void ParseReleaseJson_ReportsUpToDateWhenVersionMatches()
    {
        const string sampleJson = """
        {
          "tag_name": "v1.0.0",
          "html_url": "https://github.com/aozora-kenzu/QuickFind/releases/tag/v1.0.0",
          "assets": []
        }
        """;

        UpdateCheckResult result = GitHubUpdateService.ParseReleaseJson(sampleJson, "1.0.0", "12:00:00");

        Assert.True(result.Success);
        Assert.False(result.UpdateAvailable);
        Assert.Contains("up to date", result.StatusMessage, StringComparison.OrdinalIgnoreCase);
    }
}
