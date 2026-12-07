using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace QuickFind.Core.Services;

/// <summary>
/// Hasil pengecekan pembaruan dari GitHub Releases.
/// </summary>
public sealed record UpdateCheckResult(
    bool Success,
    bool UpdateAvailable,
    string CurrentVersion,
    string LatestVersion,
    string? DownloadUrl,
    string? AssetName,
    string? ReleasePageUrl,
    string StatusMessage);

/// <summary>
/// Layanan pengecekan dan pemasangan pembaruan portable otomatis dari repositori GitHub aozora-kenzu/QuickFind.
/// </summary>
public sealed class GitHubUpdateService
{
    public const string RepoOwner = "aozora-kenzu";
    public const string RepoName = "QuickFind";
    public const string RepoUrl = "https://github.com/aozora-kenzu/QuickFind";
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/aozora-kenzu/QuickFind/releases/latest";

    private static readonly HttpClient SharedHttpClient = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public async Task<UpdateCheckResult> CheckForUpdateAsync(
        string currentVersion,
        CancellationToken cancellationToken = default)
    {
        string normalizedCurrent = NormalizeDisplayVersion(currentVersion);
        string checkedTime = DateTime.Now.ToString("HH:mm:ss");

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
            request.Headers.UserAgent.ParseAdd($"QuickFind-Updater/{normalizedCurrent.TrimStart('v')}");

            using HttpResponseMessage response = await SharedHttpClient.SendAsync(request, cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new UpdateCheckResult(
                    Success: true,
                    UpdateAvailable: false,
                    CurrentVersion: normalizedCurrent,
                    LatestVersion: normalizedCurrent,
                    DownloadUrl: null,
                    AssetName: null,
                    ReleasePageUrl: RepoUrl + "/releases",
                    StatusMessage: $"No releases published yet on GitHub · Last checked: {checkedTime}");
            }

            if (response.StatusCode == HttpStatusCode.Forbidden ||
                response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                return new UpdateCheckResult(
                    Success: false,
                    UpdateAvailable: false,
                    CurrentVersion: normalizedCurrent,
                    LatestVersion: normalizedCurrent,
                    DownloadUrl: null,
                    AssetName: null,
                    ReleasePageUrl: RepoUrl + "/releases",
                    StatusMessage: $"GitHub API rate limit reached · Last checked: {checkedTime}");
            }

            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(
                    Success: false,
                    UpdateAvailable: false,
                    CurrentVersion: normalizedCurrent,
                    LatestVersion: normalizedCurrent,
                    DownloadUrl: null,
                    AssetName: null,
                    ReleasePageUrl: RepoUrl + "/releases",
                    StatusMessage: $"Update check failed (HTTP {(int)response.StatusCode}) · Last checked: {checkedTime}");
            }

            string json = await response.Content.ReadAsStringAsync(cancellationToken);
            return ParseReleaseJson(json, normalizedCurrent, checkedTime);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(
                Success: false,
                UpdateAvailable: false,
                CurrentVersion: normalizedCurrent,
                LatestVersion: normalizedCurrent,
                DownloadUrl: null,
                AssetName: null,
                ReleasePageUrl: RepoUrl + "/releases",
                StatusMessage: $"Unable to reach GitHub: {ex.Message}");
        }
    }

    /// <summary>
    /// Mem-parsing respons JSON GitHub Latest Release secara aman tanpa refleksi.
    /// </summary>
    public static UpdateCheckResult ParseReleaseJson(
        string json,
        string currentVersion,
        string? checkedTime = null)
    {
        string normalizedCurrent = NormalizeDisplayVersion(currentVersion);
        string timeText = checkedTime ?? DateTime.Now.ToString("HH:mm:ss");

        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            string rawTag = root.TryGetProperty("tag_name", out JsonElement tagEl)
                ? tagEl.GetString() ?? string.Empty
                : string.Empty;

            if (string.IsNullOrWhiteSpace(rawTag))
            {
                return new UpdateCheckResult(
                    Success: false,
                    UpdateAvailable: false,
                    CurrentVersion: normalizedCurrent,
                    LatestVersion: normalizedCurrent,
                    DownloadUrl: null,
                    AssetName: null,
                    ReleasePageUrl: RepoUrl + "/releases",
                    StatusMessage: $"Invalid release metadata from GitHub · Last checked: {timeText}");
            }

            string normalizedLatest = NormalizeDisplayVersion(rawTag);
            string releasePageUrl = root.TryGetProperty("html_url", out JsonElement htmlEl)
                ? htmlEl.GetString() ?? (RepoUrl + "/releases")
                : RepoUrl + "/releases";

            string? exeUrl = null;
            string? exeName = null;

            if (root.TryGetProperty("assets", out JsonElement assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement asset in assetsEl.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out JsonElement nameEl)
                        ? nameEl.GetString() ?? string.Empty
                        : string.Empty;
                    string url = asset.TryGetProperty("browser_download_url", out JsonElement urlEl)
                        ? urlEl.GetString() ?? string.Empty
                        : string.Empty;

                    if (string.IsNullOrEmpty(url))
                    {
                        continue;
                    }

                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        exeName = name;
                        exeUrl = url;
                        if (name.Equals("QuickFind.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            break;
                        }
                    }
                }
            }

            bool isNewer = IsNewerVersion(normalizedLatest, normalizedCurrent);
            string status = isNewer
                ? $"Update available: {normalizedLatest} (current {normalizedCurrent}) · Checked: {timeText}"
                : $"QuickFind {normalizedCurrent} is up to date · Last checked: {timeText}";

            return new UpdateCheckResult(
                Success: true,
                UpdateAvailable: isNewer,
                CurrentVersion: normalizedCurrent,
                LatestVersion: normalizedLatest,
                DownloadUrl: exeUrl,
                AssetName: exeName,
                ReleasePageUrl: releasePageUrl,
                StatusMessage: status);
        }
        catch (JsonException ex)
        {
            return new UpdateCheckResult(
                Success: false,
                UpdateAvailable: false,
                CurrentVersion: normalizedCurrent,
                LatestVersion: normalizedCurrent,
                DownloadUrl: null,
                AssetName: null,
                ReleasePageUrl: RepoUrl + "/releases",
                StatusMessage: $"Failed to parse release JSON: {ex.Message}");
        }
    }

    public static bool IsNewerVersion(string latestTag, string currentVersion)
    {
        (Version latestVer, bool latestPre) = ParseSemanticVersion(latestTag);
        (Version currentVer, bool currentPre) = ParseSemanticVersion(currentVersion);

        int cmp = latestVer.CompareTo(currentVer);
        if (cmp != 0)
        {
            return cmp > 0;
        }

        // Rilis stabil dianggap lebih baru daripada pra-rilis pada angka versi yang sama
        return currentPre && !latestPre;
    }

    public async Task DownloadUpdateAsync(
        string downloadUrl,
        string destinationPath,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        string? dir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, downloadUrl);
        request.Headers.UserAgent.ParseAdd("QuickFind-Updater/1.0.0");

        using HttpResponseMessage response = await SharedHttpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        response.EnsureSuccessStatusCode();

        long? totalBytes = response.Content.Headers.ContentLength;
        await using Stream contentStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var fileStream = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);

        byte[] buffer = new byte[65536];
        long totalRead = 0;
        int read;

        while ((read = await contentStream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            await fileStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            totalRead += read;

            if (totalBytes is > 0)
            {
                double pct = Math.Clamp(totalRead * 100.0 / totalBytes.Value, 0, 100);
                progress?.Report(pct);
            }
        }

        await fileStream.FlushAsync(cancellationToken);

        // Pastikan berkas .exe yang diunduh bukan halaman error HTML kecil
        if (totalRead < 512 * 1024)
        {
            throw new InvalidOperationException("Downloaded update file is unexpectedly small.");
        }

        progress?.Report(100);
    }

    /// <summary>
    /// Menjalankan skrip batch tersembunyi untuk mengganti berkas .exe portable lama setelah proses keluar lalu memulai ulang.
    /// </summary>
    public void LaunchPortableUpdateAndRestart(string downloadedExePath, string currentExePath, int currentPid)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Self-update replacement is only supported on Windows.");
        }

        string scriptPath = Path.Combine(Path.GetTempPath(), $"quickfind_update_{currentPid}.cmd");
        string scriptContent =
            $"""
            @echo off
            setlocal
            set "PID={currentPid}"
            set "SRC={downloadedExePath}"
            set "DST={currentExePath}"

            rem Tunggu hingga proses QuickFind lama benar-benar berhenti
            set /a WAIT_COUNT=0
            :wait_exit
            tasklist /FI "PID eq %PID%" 2>NUL | find /I "%PID%" >NUL
            if not errorlevel 1 (
                set /a WAIT_COUNT+=1
                if %WAIT_COUNT% GEQ 20 goto replace_exe
                timeout /t 1 /nobreak >NUL
                goto wait_exit
            )

            :replace_exe
            set /a TRY_COUNT=0
            :retry_move
            move /Y "%SRC%" "%DST%" >NUL 2>&1
            if errorlevel 1 (
                set /a TRY_COUNT+=1
                if %TRY_COUNT% GEQ 10 goto cleanup
                timeout /t 1 /nobreak >NUL
                goto retry_move
            )

            start "" "%DST%"

            :cleanup
            del "%~f0" >NUL 2>&1
            """;

        File.WriteAllText(scriptPath, scriptContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/C \"{scriptPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        });
    }

    private static string NormalizeDisplayVersion(string raw)
    {
        string trimmed = raw.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return "v1.0.0";
        }

        return trimmed.StartsWith('v') || trimmed.StartsWith('V')
            ? "v" + trimmed[1..]
            : "v" + trimmed;
    }

    private static (Version CoreVersion, bool IsPreRelease) ParseSemanticVersion(string raw)
    {
        string s = raw.Trim().TrimStart('v', 'V');
        int dashIdx = s.IndexOf('-');
        bool isPre = dashIdx >= 0;
        if (dashIdx >= 0)
        {
            s = s[..dashIdx];
        }

        string[] parts = s.Split('.');
        int major = parts.Length > 0 && int.TryParse(parts[0], out int ma) ? ma : 0;
        int minor = parts.Length > 1 && int.TryParse(parts[1], out int mi) ? mi : 0;
        int patch = parts.Length > 2 && int.TryParse(parts[2], out int pa) ? pa : 0;

        return (new Version(major, minor, patch), isPre);
    }
}
