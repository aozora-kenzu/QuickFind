using QuickFind.Core.Models;
using QuickFind.Core.Services;
using Xunit;

namespace QuickFind.Core.Tests;

/// <summary>
/// Pengujian portabilitas penyimpanan settings.json, window-state.json, dan quickfind.log di folder data/.
/// </summary>
public sealed class PortableStorageTests
{
    [Fact]
    public void SettingsAndWindowState_PersistPortablyInsideDataDirectory()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), $"quickfind_portable_test_{Guid.NewGuid():N}");

        try
        {
            string dataDir = SettingsStore.ResolveDataDirectory(tempRoot);
            Assert.Equal(Path.Combine(tempRoot, "data"), dataDir);
            Assert.True(Directory.Exists(dataDir));

            var settings = new AppSettings
            {
                ExcludedDirectories = ["$Recycle.Bin", "node_modules"]
            };
            SettingsStore.Save(settings, dataDir);

            AppSettings loadedSettings = SettingsStore.Load(dataDir);
            Assert.Equal(["$Recycle.Bin", "node_modules"], loadedSettings.ExcludedDirectories);

            var winState = new WindowStateData
            {
                Width = 1400,
                Height = 820,
                X = 120,
                Y = 90,
                IsMaximized = true,
                IsPreviewVisible = false,
                PreviewWidth = 410,
                IsLogsVisible = true,
                LogsHeight = 200
            };
            SettingsStore.SaveWindowState(winState, dataDir);

            WindowStateData loadedState = SettingsStore.LoadWindowState(dataDir);
            Assert.Equal(1400, loadedState.Width);
            Assert.Equal(820, loadedState.Height);
            Assert.Equal(120, loadedState.X);
            Assert.Equal(90, loadedState.Y);
            Assert.True(loadedState.IsMaximized);
            Assert.False(loadedState.IsPreviewVisible);
            Assert.Equal(410, loadedState.PreviewWidth);
            Assert.True(loadedState.IsLogsVisible);
            Assert.Equal(200, loadedState.LogsHeight);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void AppLogService_WritesFormattedLinesToLogFile()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), $"quickfind_log_test_{Guid.NewGuid():N}");

        try
        {
            string logsDir = SettingsStore.ResolveLogsDirectory(tempRoot);
            var logger = new AppLogService(logsDir);

            logger.Info("Index", "Scan started");
            logger.Ok("Index", "Indexed 100 items");

            Assert.Equal(2, logger.GetSnapshot().Count);
            Assert.True(File.Exists(logger.LogFilePath));

            string content = File.ReadAllText(logger.LogFilePath);
            Assert.Contains("[INFO] [Index] Scan started", content);
            Assert.Contains("[OK] [Index] Indexed 100 items", content);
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
