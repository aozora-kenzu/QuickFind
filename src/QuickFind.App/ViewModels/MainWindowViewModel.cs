using System.Collections.ObjectModel;
using System.Reflection;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuickFind.App.Services;
using QuickFind.Core.Indexing;
using QuickFind.Core.Models;
using QuickFind.Core.Search;
using QuickFind.Core.Services;

namespace QuickFind.App.ViewModels;

/// <summary>
/// Item folder untuk daftar penjelajah folder di dalam modal pemilih folder.
/// </summary>
public sealed record FolderNodeItem(string Name, string FullPath);

/// <summary>
/// ViewModel utama QuickFind yang mengatur pencarian ter-debounce, preview, live logs, toast, dan aksi berkas.
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly HybridIndexService _indexService = new();
    private readonly SearchEngine _searchEngine = new();
    private readonly WindowsShellService _shellService = new();
    private readonly FilePreviewService _previewService = new();
    private readonly FileIconService _iconService = new();
    private readonly GitHubUpdateService _updateService = new();
    private readonly AppLogService _logService = new();
    private readonly AppSettings _settings;
    private WindowStateData _windowState;

    private CancellationTokenSource? _searchDebounceCts;
    private CancellationTokenSource? _previewCts;
    private string? _lastSearchSignature;
    private string? _lastPreviewItemPath;
    private bool _disposed;

    public MainWindowViewModel()
    {
        _settings = SettingsStore.Load();
        _windowState = SettingsStore.LoadWindowState();
        _isPreviewVisible = _windowState.IsPreviewVisible;
        _isLogsVisible = _windowState.IsLogsVisible;
        IsAdmin = _indexService.IsAdministrator;
        IndexModeBadge = IsAdmin ? "NTFS MFT" : "Standard";

        IReadOnlyList<string> drives = HybridIndexService.GetAvailableDrives();
        AvailableDrives = new ObservableCollection<string>(new[] { "All Drives" }.Concat(drives));
        BrowserDrives = new ObservableCollection<string>(drives);
        _selectedDrive = "All Drives";

        Version? asmVer = Assembly.GetEntryAssembly()?.GetName().Version;
        AppVersion = asmVer != null
            ? $"v{asmVer.Major}.{asmVer.Minor}.{Math.Max(0, asmVer.Build)}"
            : "v1.0.1";
        _updateStatusText = $"QuickFind {AppVersion} | Click to check GitHub releases";

        _indexService.StatusChanged += OnIndexStatusChanged;
        _indexService.LogEmitted += OnIndexLogEmitted;
        _logService.EntryAdded += OnLogEntryAdded;

        _logService.Info("App", $"QuickFind {AppVersion} initialized (Portable data: {SettingsStore.ResolveDataDirectory()})");
    }

    public Func<string, Task>? CopyToClipboardHandler { get; set; }
    public Action? CloseApplicationHandler { get; set; }
    public Action? FocusSearchBoxHandler { get; set; }
    public Action? ResetResultsScrollHandler { get; set; }

    public ObservableCollection<FileItemViewModel> Results { get; } = [];
    public ObservableCollection<ToastMessage> Toasts { get; } = [];
    public ObservableCollection<AppLogEntry> Logs { get; } = [];
    public ObservableCollection<string> AvailableDrives { get; }
    public ObservableCollection<string> BrowserDrives { get; }
    public ObservableCollection<FolderNodeItem> FolderBrowserSubfolders { get; } = [];

    public IReadOnlyList<string> SizeFilterOptions { get; } =
    [
        "Any Size",
        "< 1 MB",
        "1 - 10 MB",
        "10 - 100 MB",
        "> 100 MB"
    ];

    public IReadOnlyList<string> DateFilterOptions { get; } =
    [
        "Any Date",
        "Today",
        "Last 7 Days",
        "Last 30 Days",
        "This Year"
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSearchText))]
    [NotifyPropertyChangedFor(nameof(HasActiveCriteria))]
    [NotifyPropertyChangedFor(nameof(IsSearchIdle))]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _useRegex;

    [ObservableProperty]
    private bool _caseSensitive;

    [ObservableProperty]
    private bool _matchFullPath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActiveCriteria))]
    [NotifyPropertyChangedFor(nameof(IsSearchIdle))]
    private FileCategory _selectedCategory = FileCategory.All;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActiveCriteria))]
    [NotifyPropertyChangedFor(nameof(IsSearchIdle))]
    private string _extensionFilter = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActiveCriteria))]
    [NotifyPropertyChangedFor(nameof(IsSearchIdle))]
    private int _selectedSizeIndex;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActiveCriteria))]
    [NotifyPropertyChangedFor(nameof(IsSearchIdle))]
    private int _selectedDateIndex;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IdleSubtitleText))]
    private string _selectedDrive;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasScopeFolder))]
    [NotifyPropertyChangedFor(nameof(ScopeFolderLabel))]
    [NotifyPropertyChangedFor(nameof(ScopeFolderTooltip))]
    [NotifyPropertyChangedFor(nameof(IdleSubtitleText))]
    private string _scopeFolder = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedItem))]
    private FileItemViewModel? _selectedItem;

    [ObservableProperty]
    private bool _isPreviewVisible;

    [ObservableProperty]
    private bool _isLogsVisible;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreviewItem))]
    [NotifyPropertyChangedFor(nameof(IsImagePreview))]
    [NotifyPropertyChangedFor(nameof(IsTextPreview))]
    [NotifyPropertyChangedFor(nameof(IsFolderPreview))]
    [NotifyPropertyChangedFor(nameof(IsMetadataOnlyPreview))]
    private FilePreviewData? _previewData;

    [ObservableProperty]
    private Bitmap? _previewBitmap;

    [ObservableProperty]
    private bool _isPreviewLoading;

    [ObservableProperty]
    private bool _isDeleteModalOpen;

    [ObservableProperty]
    private FileItemViewModel? _pendingDeleteItem;

    [ObservableProperty]
    private bool _isFolderModalOpen;

    [ObservableProperty]
    private string _folderBrowserPath = string.Empty;

    [ObservableProperty]
    private FolderNodeItem? _selectedBrowserFolder;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFolderBrowserError))]
    private string? _folderBrowserError;

    [ObservableProperty]
    private bool _isAboutModalOpen;

    [ObservableProperty]
    private string _updateStatusText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateActionButtonText))]
    [NotifyPropertyChangedFor(nameof(CanTriggerUpdateAction))]
    private bool _isCheckingUpdate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateActionButtonText))]
    [NotifyPropertyChangedFor(nameof(CanTriggerUpdateAction))]
    private bool _isDownloadingUpdate;

    [ObservableProperty]
    private double _updateDownloadProgress;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateActionButtonText))]
    private bool _hasAvailableUpdate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UpdateActionButtonText))]
    private string? _availableUpdateVersion;

    private string? _availableUpdateDownloadUrl;
    private string? _availableUpdateChecksumUrl;
    private string? _availableUpdateReleaseUrl;

    public string AppVersion { get; }
    public string AppDeveloper => "Aozora Kenzu";
    public string AppOrganization => "AKZ Team";
    public string AppEmail => "aozora@botsec.dev";
    public string AppWebsite => "https://botsec.dev";
    public string AppTelegram => "https://t.me/AozoraKZ";
    public string AppGitHubRepo => GitHubUpdateService.RepoUrl;
    public string AppLicense => "MIT License (Copyright © 2026 Aozora Kenzu / AKZ Team)";
    public string AppBuiltWith => "C# + .NET 10 + Avalonia UI 12";
    public string AppFolder => AppContext.BaseDirectory.TrimEnd('\\');
    public string LogFilePath => _logService.LogFilePath;

    public bool CanTriggerUpdateAction => !IsCheckingUpdate && !IsDownloadingUpdate;

    public string UpdateActionButtonText
    {
        get
        {
            if (IsCheckingUpdate)
            {
                return "Checking...";
            }

            if (IsDownloadingUpdate)
            {
                return "Downloading...";
            }

            if (HasAvailableUpdate && !string.IsNullOrEmpty(AvailableUpdateVersion))
            {
                return $"Update & Restart ({AvailableUpdateVersion})";
            }

            return "Check App Update";
        }
    }

    [ObservableProperty]
    private string _indexModeBadge;

    [ObservableProperty]
    private string _statusMessage = "Initializing index...";

    [ObservableProperty]
    private bool _isAdmin;

    [ObservableProperty]
    private bool _isIndexing = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IdleSubtitleText))]
    private int _totalIndexedCount;

    [ObservableProperty]
    private string _matchSummaryText = "Ready to search";

    [ObservableProperty]
    private string _elapsedText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRegexError))]
    private string? _regexError;

    [ObservableProperty]
    private bool _hasNoMatches;

    public bool HasSearchText => !string.IsNullOrEmpty(SearchText);
    public bool HasSelectedItem => SelectedItem != null;
    public bool HasRegexError => !string.IsNullOrEmpty(RegexError);
    public bool HasScopeFolder => !string.IsNullOrEmpty(ScopeFolder);
    public bool HasFolderBrowserError => !string.IsNullOrEmpty(FolderBrowserError);
    public bool HasPreviewItem => PreviewData != null;
    public bool IsImagePreview => PreviewData?.Kind == PreviewKind.Image;
    public bool IsTextPreview => PreviewData?.Kind == PreviewKind.Text;
    public bool IsFolderPreview => PreviewData?.Kind == PreviewKind.Folder;
    public bool IsMetadataOnlyPreview => PreviewData?.Kind == PreviewKind.MetadataOnly;

    public string ScopeFolderLabel
    {
        get
        {
            if (string.IsNullOrEmpty(ScopeFolder))
            {
                return string.Empty;
            }

            string? leaf = Path.GetFileName(ScopeFolder.TrimEnd('\\'));
            return string.IsNullOrEmpty(leaf) ? ScopeFolder : leaf;
        }
    }

    public string ScopeFolderTooltip => HasScopeFolder
        ? $"Folder Scope: {ScopeFolder} (Click to change)"
        : "Select specific folder scope";

    // Hasil hanya ditampilkan bila pengguna mengetik query atau memilih tab/filter selain default
    public bool HasActiveCriteria =>
        !string.IsNullOrWhiteSpace(SearchText) ||
        SelectedCategory != FileCategory.All ||
        !string.IsNullOrWhiteSpace(ExtensionFilter) ||
        SelectedSizeIndex != 0 ||
        SelectedDateIndex != 0;

    public bool IsSearchIdle => !HasActiveCriteria;

    public string IdleSubtitleText
    {
        get
        {
            if (HasScopeFolder)
            {
                return $"Type a filename, wildcard, or filter to search inside \"{ScopeFolder}\".";
            }

            if (!string.IsNullOrWhiteSpace(SelectedDrive) &&
                !SelectedDrive.Equals("All Drives", StringComparison.OrdinalIgnoreCase))
            {
                return $"Type a filename, wildcard, or filter to search in {SelectedDrive} ({TotalIndexedCount:N0} total indexed).";
            }

            return $"Type a filename, wildcard, or filter to search across {TotalIndexedCount:N0} indexed items.";
        }
    }

    public WindowStateData GetSavedWindowState() => _windowState;

    public void SaveWindowLayout(
        bool isMaximized,
        double width,
        double height,
        int? x,
        int? y,
        double previewWidth,
        double logsHeight)
    {
        _windowState = new WindowStateData
        {
            IsMaximized = isMaximized,
            Width = Math.Max(860, width),
            Height = Math.Max(540, height),
            X = x,
            Y = y,
            IsPreviewVisible = IsPreviewVisible,
            PreviewWidth = Math.Clamp(previewWidth, 240, 640),
            IsLogsVisible = IsLogsVisible,
            LogsHeight = Math.Clamp(logsHeight, 110, 360)
        };
        SettingsStore.SaveWindowState(_windowState);
    }

    public async Task InitializeAsync()
    {
        await _indexService.StartAsync(_settings.ExcludedDirectories);
    }

    partial void OnSearchTextChanged(string value) => TriggerDebouncedSearch();
    partial void OnUseRegexChanged(bool value) => TriggerDebouncedSearch();
    partial void OnCaseSensitiveChanged(bool value) => TriggerDebouncedSearch();
    partial void OnMatchFullPathChanged(bool value) => TriggerDebouncedSearch();
    partial void OnSelectedCategoryChanged(FileCategory value) => TriggerDebouncedSearch();
    partial void OnExtensionFilterChanged(string value) => TriggerDebouncedSearch();
    partial void OnSelectedSizeIndexChanged(int value) => TriggerDebouncedSearch();
    partial void OnSelectedDateIndexChanged(int value) => TriggerDebouncedSearch();
    partial void OnSelectedDriveChanged(string value) => TriggerDebouncedSearch();
    partial void OnScopeFolderChanged(string value) => TriggerDebouncedSearch();

    partial void OnIsPreviewVisibleChanged(bool value)
    {
        _windowState.IsPreviewVisible = value;
        SettingsStore.SaveWindowState(_windowState);

        if (value)
        {
            _ = LoadPreviewForSelectedAsync();
        }
        else
        {
            ClearPreview();
        }
    }

    partial void OnIsLogsVisibleChanged(bool value)
    {
        _windowState.IsLogsVisible = value;
        SettingsStore.SaveWindowState(_windowState);
    }

    partial void OnSelectedItemChanged(FileItemViewModel? value)
    {
        if (IsPreviewVisible)
        {
            _ = LoadPreviewForSelectedAsync();
        }
    }

    private void OnIndexLogEmitted(object? sender, IndexLogEventArgs e)
    {
        _logService.Write(e.Level, "Index", e.Message);
    }

    private void OnLogEntryAdded(object? sender, AppLogEntry entry)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed)
            {
                return;
            }

            Logs.Add(entry);
            while (Logs.Count > 300)
            {
                Logs.RemoveAt(0);
            }
        });
    }

    private void OnIndexStatusChanged(object? sender, IndexStatusEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed)
            {
                return;
            }

            bool countChanged = TotalIndexedCount != e.TotalCount;
            bool finishedScan = IsIndexing && !e.IsIndexing;

            IsIndexing = e.IsIndexing;
            TotalIndexedCount = e.TotalCount;
            StatusMessage = e.StatusMessage;
            IndexModeBadge = e.Mode switch
            {
                IndexMode.NtfsMft => "NTFS MFT",
                IndexMode.Hybrid => "Hybrid MFT",
                IndexMode.Cache => "Cached",
                IndexMode.StandardParallel => "Standard Scan",
                _ => IsAdmin ? "NTFS MFT" : "Standard"
            };

            // Hanya jalankan pencarian ulang saat scan baru saja selesai atau jumlah entri berubah
            // ketika kriteria pencarian/filter memang aktif.
            if (HasActiveCriteria && (finishedScan || countChanged))
            {
                TriggerDebouncedSearch(immediate: true, forceRefresh: false);
            }
        });
    }

    private void TriggerDebouncedSearch(bool immediate = false, bool forceRefresh = false)
    {
        _searchDebounceCts?.Cancel();
        _searchDebounceCts?.Dispose();
        var cts = new CancellationTokenSource();
        _searchDebounceCts = cts;
        CancellationToken ct = cts.Token;

        _ = RunSearchAsync(immediate ? 0 : 60, ct, forceRefresh);
    }

    private async Task RunSearchAsync(int delayMs, CancellationToken ct, bool forceRefresh = false)
    {
        try
        {
            if (delayMs > 0)
            {
                await Task.Delay(delayMs, ct);
            }

            if (IsSearchIdle)
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (ct.IsCancellationRequested || _disposed)
                    {
                        return;
                    }

                    _lastSearchSignature = null;
                    _lastPreviewItemPath = null;
                    Results.Clear();
                    SelectedItem = null;
                    ClearPreview();
                    RegexError = null;
                    HasNoMatches = false;
                    MatchSummaryText = "Ready to search";
                    ElapsedText = string.Empty;
                });
                return;
            }

            FileEntry[] snapshot = _indexService.GetSnapshot();
            string searchSignature = string.Join(
                "\u001f",
                SearchText,
                UseRegex,
                CaseSensitive,
                MatchFullPath,
                SelectedCategory,
                ExtensionFilter,
                SelectedSizeIndex,
                SelectedDateIndex,
                SelectedDrive,
                ScopeFolder,
                _indexService.TotalCount);

            if (!forceRefresh &&
                string.Equals(_lastSearchSignature, searchSignature, StringComparison.Ordinal))
            {
                return;
            }

            var query = new SearchQuery
            {
                RawText = SearchText,
                UseRegex = UseRegex,
                CaseSensitive = CaseSensitive,
                MatchFullPath = MatchFullPath,
                Category = SelectedCategory,
                ExtensionFilter = ExtensionFilter,
                SizeFilter = (SizeFilterOption)Math.Clamp(SelectedSizeIndex, 0, 4),
                DateFilter = (DateFilterOption)Math.Clamp(SelectedDateIndex, 0, 4),
                DriveFilter = SelectedDrive,
                ScopeFolder = ScopeFolder,
                MaxResults = 2000
            };

            SearchResult result = await Task.Run(() => _searchEngine.Search(snapshot, query, ct), ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            var viewItems = new List<FileItemViewModel>(result.Items.Count);
            foreach (FileEntry entry in result.Items)
            {
                (string iconName, IBrush iconBrush) = _iconService.ResolveIcon(entry);
                viewItems.Add(new FileItemViewModel(entry, iconName, iconBrush));
            }

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (ct.IsCancellationRequested || _disposed)
                {
                    return;
                }

                string previousSignature = _lastSearchSignature ?? string.Empty;
                bool queryOrFilterChanged = !string.Equals(previousSignature, searchSignature, StringComparison.Ordinal);

                RegexError = result.ErrorMessage;
                _lastSearchSignature = searchSignature;

                string? previousSelectedPath = SelectedItem?.FullPath;
                Results.Clear();
                foreach (FileItemViewModel vm in viewItems)
                {
                    Results.Add(vm);
                }

                if (queryOrFilterChanged)
                {
                    ResetResultsScrollHandler?.Invoke();
                }

                HasNoMatches = Results.Count == 0 && string.IsNullOrEmpty(result.ErrorMessage);
                MatchSummaryText = result.TotalMatches > result.Items.Count
                    ? $"Showing {result.Items.Count:N0} of {result.TotalMatches:N0} matches"
                    : $"{result.TotalMatches:N0} matches";
                ElapsedText = $"{result.ElapsedMs:0.0} ms";

                FileItemViewModel? matchedItem = null;
                if (!string.IsNullOrEmpty(previousSelectedPath))
                {
                    for (int i = 0; i < Results.Count; i++)
                    {
                        if (string.Equals(Results[i].FullPath, previousSelectedPath, StringComparison.OrdinalIgnoreCase))
                        {
                            matchedItem = Results[i];
                            break;
                        }
                    }
                }

                FileItemViewModel? nextSelection = matchedItem ?? Results.FirstOrDefault();
                if (!ReferenceEquals(SelectedItem, nextSelection))
                {
                    SelectedItem = nextSelection;
                }
                else if (SelectedItem != null && IsPreviewVisible &&
                         !string.Equals(_lastPreviewItemPath, SelectedItem.FullPath, StringComparison.OrdinalIgnoreCase))
                {
                    _ = LoadPreviewForSelectedAsync();
                }

                if (SelectedItem == null)
                {
                    ClearPreview();
                }
            });
        }
        catch (OperationCanceledException)
        {
            // Pencarian dibatalkan oleh input baru dari pengguna
        }
    }

    private async Task LoadPreviewForSelectedAsync()
    {
        _previewCts?.Cancel();
        _previewCts?.Dispose();
        var cts = new CancellationTokenSource();
        _previewCts = cts;
        CancellationToken ct = cts.Token;

        FileItemViewModel? target = SelectedItem;
        if (target == null)
        {
            ClearPreview();
            return;
        }

        if (string.Equals(_lastPreviewItemPath, target.FullPath, StringComparison.OrdinalIgnoreCase) &&
            PreviewData != null &&
            (!IsImagePreview || PreviewBitmap != null))
        {
            return;
        }

        IsPreviewLoading = true;
        try
        {
            FilePreviewData data = await _previewService.LoadPreviewAsync(target.Entry, ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            Bitmap? loadedBitmap = null;
            if (data.Kind == PreviewKind.Image && !string.IsNullOrEmpty(data.ImagePath))
            {
                loadedBitmap = await Task.Run(() =>
                {
                    try
                    {
                        using FileStream fs = File.OpenRead(data.ImagePath);
                        return Bitmap.DecodeToWidth(fs, 720);
                    }
                    catch
                    {
                        return null;
                    }
                }, ct);
            }

            if (ct.IsCancellationRequested)
            {
                loadedBitmap?.Dispose();
                return;
            }

            // Hanya ganti PreviewData dan PreviewBitmap setelah bitmap siap agar transisi tidak berkedip kosong
            Bitmap? oldBitmap = PreviewBitmap;
            _lastPreviewItemPath = target.FullPath;
            PreviewBitmap = loadedBitmap;
            PreviewData = data;
            oldBitmap?.Dispose();
        }
        catch (OperationCanceledException)
        {
            // Preview dibatalkan karena pilihan berubah
        }
        finally
        {
            if (!ct.IsCancellationRequested)
            {
                IsPreviewLoading = false;
            }
        }
    }

    private void ClearPreview()
    {
        _lastPreviewItemPath = null;
        Bitmap? old = PreviewBitmap;
        PreviewBitmap = null;
        PreviewData = null;
        old?.Dispose();
    }

    [RelayCommand]
    private void ToggleLogs()
    {
        IsLogsVisible = !IsLogsVisible;
    }

    [RelayCommand]
    private void ClearLogs()
    {
        _logService.ClearMemory();
        Logs.Clear();
    }

    [RelayCommand]
    private void OpenLogFile()
    {
        try
        {
            if (File.Exists(_logService.LogFilePath))
            {
                _shellService.OpenInExplorer(_logService.LogFilePath);
            }
            else
            {
                _shellService.OpenFile(SettingsStore.ResolveLogsDirectory());
            }
        }
        catch (Exception ex)
        {
            ShowToast("Log Error", ex.Message, ToastSeverity.Error);
        }
    }

    [RelayCommand]
    private void SelectCategory(string categoryName)
    {
        if (Enum.TryParse(categoryName, ignoreCase: true, out FileCategory category))
        {
            SelectedCategory = category;
        }
    }

    [RelayCommand]
    private void ClearSearch()
    {
        if (IsSearchIdle && HasScopeFolder)
        {
            ScopeFolder = string.Empty;
        }

        SearchText = string.Empty;
        ExtensionFilter = string.Empty;
        SelectedCategory = FileCategory.All;
        SelectedSizeIndex = 0;
        SelectedDateIndex = 0;
        SelectedDrive = "All Drives";
        RegexError = null;
    }

    [RelayCommand]
    private async Task OpenFolderModalAsync()
    {
        string startPath = HasScopeFolder && Directory.Exists(ScopeFolder)
            ? ScopeFolder
            : (!string.IsNullOrWhiteSpace(SelectedDrive) &&
               !SelectedDrive.Equals("All Drives", StringComparison.OrdinalIgnoreCase) &&
               Directory.Exists(SelectedDrive)
                ? SelectedDrive
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

        if (string.IsNullOrEmpty(startPath) || !Directory.Exists(startPath))
        {
            startPath = BrowserDrives.FirstOrDefault() ?? @"C:\";
        }

        IsFolderModalOpen = true;
        await LoadFolderBrowserAsync(startPath);
    }

    [RelayCommand]
    private async Task NavigateFolderBrowserAsync(string? targetPath)
    {
        string candidate = string.IsNullOrWhiteSpace(targetPath) ? FolderBrowserPath : targetPath;
        await LoadFolderBrowserAsync(candidate);
    }

    [RelayCommand]
    private async Task NavigateUpFolderBrowserAsync()
    {
        if (string.IsNullOrWhiteSpace(FolderBrowserPath))
        {
            return;
        }

        DirectoryInfo? parent = Directory.GetParent(FolderBrowserPath.TrimEnd('\\'));
        if (parent != null)
        {
            await LoadFolderBrowserAsync(parent.FullName);
        }
    }

    [RelayCommand]
    private void ConfirmFolderScope()
    {
        string normalized = SearchQueryParser.NormalizeScopeFolder(FolderBrowserPath);
        if (string.IsNullOrEmpty(normalized) || !Directory.Exists(normalized))
        {
            FolderBrowserError = $"Directory does not exist: {FolderBrowserPath}";
            return;
        }

        ScopeFolder = normalized;
        IsFolderModalOpen = false;
        FocusSearchBoxHandler?.Invoke();
        _logService.Info("Search", $"Folder scope set: {ScopeFolder}");
        ShowToast("Folder Scope Set", ScopeFolder, ToastSeverity.Success);
    }

    [RelayCommand]
    private void CancelFolderModal()
    {
        IsFolderModalOpen = false;
        FolderBrowserError = null;
    }

    [RelayCommand]
    private void ClearScopeFolder()
    {
        if (!HasScopeFolder)
        {
            return;
        }

        ScopeFolder = string.Empty;
        IsFolderModalOpen = false;
        _logService.Info("Search", "Folder scope cleared.");
        ShowToast("Folder Scope Cleared", "Searching across selected drives.", ToastSeverity.Info);
    }

    [RelayCommand]
    private void SearchInSelectedFolder()
    {
        if (SelectedItem == null)
        {
            return;
        }

        string targetFolder = SelectedItem.IsDirectory
            ? SelectedItem.FullPath
            : SelectedItem.ParentPath;

        string normalized = SearchQueryParser.NormalizeScopeFolder(targetFolder);
        if (string.IsNullOrEmpty(normalized))
        {
            return;
        }

        ScopeFolder = normalized;
        SearchText = string.Empty;
        FocusSearchBoxHandler?.Invoke();
        _logService.Info("Search", $"Folder scope set from item: {ScopeFolder}");
        ShowToast("Folder Scope Set", ScopeFolder, ToastSeverity.Success);
    }

    private async Task LoadFolderBrowserAsync(string rawPath)
    {
        string normalized = SearchQueryParser.NormalizeScopeFolder(rawPath);
        if (string.IsNullOrEmpty(normalized) || !Directory.Exists(normalized))
        {
            FolderBrowserError = $"Directory not found: {rawPath}";
            return;
        }

        FolderBrowserError = null;
        FolderBrowserPath = normalized;

        List<FolderNodeItem> children = await Task.Run(() =>
        {
            var items = new List<FolderNodeItem>();
            try
            {
                foreach (string dir in Directory.EnumerateDirectories(
                    normalized,
                    "*",
                    new EnumerationOptions { IgnoreInaccessible = true }))
                {
                    string name = Path.GetFileName(dir);
                    if (!string.IsNullOrEmpty(name))
                    {
                        items.Add(new FolderNodeItem(name, dir));
                    }
                }

                items.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            }
            catch
            {
                // Abaikan error enumerasi direktori yang terkunci
            }

            return items;
        });

        FolderBrowserSubfolders.Clear();
        foreach (FolderNodeItem item in children)
        {
            FolderBrowserSubfolders.Add(item);
        }

        SelectedBrowserFolder = null;
    }

    [RelayCommand]
    private void ApplyQuickQuery(string sampleQuery)
    {
        SearchText = sampleQuery;
    }

    [RelayCommand]
    private void TogglePreview()
    {
        IsPreviewVisible = !IsPreviewVisible;
    }

    [RelayCommand]
    private void OpenSelected()
    {
        if (SelectedItem == null)
        {
            return;
        }

        try
        {
            _shellService.OpenFile(SelectedItem.FullPath);
            _logService.Info("Shell", $"Opened: {SelectedItem.FullPath}");
        }
        catch (Exception ex)
        {
            _logService.Error("Shell", $"Open failed: {ex.Message}");
            ShowToast("Open Failed", ex.Message, ToastSeverity.Error);
        }
    }

    [RelayCommand]
    private void OpenInExplorer()
    {
        if (SelectedItem == null)
        {
            return;
        }

        try
        {
            _shellService.OpenInExplorer(SelectedItem.FullPath);
        }
        catch (Exception ex)
        {
            _logService.Error("Shell", $"Explorer failed: {ex.Message}");
            ShowToast("Explorer Error", ex.Message, ToastSeverity.Error);
        }
    }

    [RelayCommand]
    private async Task CopyPathAsync()
    {
        if (SelectedItem == null || CopyToClipboardHandler == null)
        {
            return;
        }

        try
        {
            await CopyToClipboardHandler(SelectedItem.FullPath);
            ShowToast("Copied to Clipboard", SelectedItem.FullPath, ToastSeverity.Success);
        }
        catch (Exception ex)
        {
            ShowToast("Clipboard Error", ex.Message, ToastSeverity.Error);
        }
    }

    [RelayCommand]
    private void OpenTerminal()
    {
        if (SelectedItem == null)
        {
            return;
        }

        try
        {
            _shellService.OpenTerminalHere(SelectedItem.FullPath);
            _logService.Info("Shell", $"Opened terminal at: {SelectedItem.FullPath}");
        }
        catch (Exception ex)
        {
            _logService.Error("Shell", $"Terminal failed: {ex.Message}");
            ShowToast("Terminal Error", ex.Message, ToastSeverity.Error);
        }
    }

    [RelayCommand]
    private void RequestDelete()
    {
        if (SelectedItem == null)
        {
            return;
        }

        PendingDeleteItem = SelectedItem;
        IsDeleteModalOpen = true;
    }

    [RelayCommand]
    private void CancelDelete()
    {
        IsDeleteModalOpen = false;
        PendingDeleteItem = null;
    }

    [RelayCommand]
    private void ConfirmDelete()
    {
        FileItemViewModel? item = PendingDeleteItem;
        IsDeleteModalOpen = false;
        PendingDeleteItem = null;

        if (item == null)
        {
            return;
        }

        try
        {
            bool deleted = _shellService.MoveToRecycleBin(item.FullPath);
            if (deleted)
            {
                _indexService.RemoveFromIndex(item.FullPath);
                Results.Remove(item);
                if (SelectedItem == item)
                {
                    SelectedItem = Results.FirstOrDefault();
                }

                _logService.Ok("Shell", $"Moved to Recycle Bin: {item.FullPath}");
                ShowToast("Moved to Recycle Bin", item.Name, ToastSeverity.Success);
            }
            else
            {
                _logService.Warn("Shell", $"Failed to move to Recycle Bin: {item.FullPath}");
                ShowToast("Delete Failed", $"Could not move '{item.Name}' to Recycle Bin.", ToastSeverity.Error);
            }
        }
        catch (Exception ex)
        {
            _logService.Error("Shell", $"Delete error: {ex.Message}");
            ShowToast("Delete Error", ex.Message, ToastSeverity.Error);
        }
    }

    [RelayCommand]
    private async Task ReindexAsync()
    {
        _logService.Info("Index", "Manual full re-index requested (F5).");
        ShowToast("Re-indexing", "Refreshing file index in background...", ToastSeverity.Info);
        await _indexService.RefreshIndexAsync(loadCacheFirst: false);
        ShowToast("Index Complete", $"Indexed {TotalIndexedCount:N0} items.", ToastSeverity.Success);
    }

    [RelayCommand]
    private void RestartAsAdmin()
    {
        if (IsAdmin)
        {
            ShowToast("Already Elevated", "QuickFind is already running with Administrator privileges.", ToastSeverity.Info);
            return;
        }

        bool started = _shellService.RestartAsAdministrator();
        if (started)
        {
            _logService.Info("App", "Restarting with Administrator privileges.");
            Program.ReleaseSingleInstance();
            CloseApplicationHandler?.Invoke();
        }
        else
        {
            _logService.Warn("App", "UAC elevation cancelled by user.");
            ShowToast("Elevation Cancelled", "Administrator permission was declined. Continuing in Standard mode.", ToastSeverity.Warning);
        }
    }

    [RelayCommand]
    private void OpenAboutModal()
    {
        IsAboutModalOpen = true;
    }

    [RelayCommand]
    private void CloseAboutModal()
    {
        IsAboutModalOpen = false;
    }

    [RelayCommand]
    private async Task CheckOrApplyUpdateAsync()
    {
        if (!CanTriggerUpdateAction)
        {
            return;
        }

        if (HasAvailableUpdate)
        {
            if (string.IsNullOrEmpty(_availableUpdateDownloadUrl))
            {
                OpenExternalUrl(_availableUpdateReleaseUrl ?? AppGitHubRepo + "/releases");
                ShowToast("Open Release Page", "No direct .exe asset found; opened GitHub Releases page.", ToastSeverity.Info);
                return;
            }

            string? currentExe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(currentExe) || !currentExe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                ShowToast("Update Unavailable", "Self-replacement is only supported from the compiled .exe.", ToastSeverity.Warning);
                return;
            }

            string updatesDir = SettingsStore.ResolveUpdatesDirectory();
            string stagedExe = Path.Combine(updatesDir, $"QuickFind.update.{Environment.ProcessId}.exe");
            IsDownloadingUpdate = true;
            UpdateDownloadProgress = 0;
            UpdateStatusText = $"Downloading {AvailableUpdateVersion}...";
            _logService.Info("Updater", $"Downloading update {AvailableUpdateVersion} into data/updates/...");

            try
            {
                var progress = new Progress<double>(pct =>
                {
                    UpdateDownloadProgress = pct;
                    UpdateStatusText = $"Downloading {AvailableUpdateVersion}... {pct:0}%";
                });

                await _updateService.DownloadUpdateAsync(
                    _availableUpdateDownloadUrl,
                    stagedExe,
                    _availableUpdateChecksumUrl,
                    progress);

                UpdateStatusText = "Verified SHA-256. Applying update and restarting QuickFind...";
                _logService.Ok("Updater", $"Update {AvailableUpdateVersion} verified and staged.");

                Program.ReleaseSingleInstance();
                _updateService.LaunchPortableUpdateAndRestart(stagedExe, currentExe, Environment.ProcessId);
                CloseApplicationHandler?.Invoke();
            }
            catch (Exception ex)
            {
                IsDownloadingUpdate = false;
                UpdateStatusText = $"Download failed: {ex.Message}";
                _logService.Error("Updater", $"Update failed: {ex.Message}");
                ShowToast("Update Failed", ex.Message, ToastSeverity.Error);
            }

            return;
        }

        IsCheckingUpdate = true;
        UpdateStatusText = "Checking GitHub for updates...";
        _logService.Info("Updater", "Checking GitHub Releases for latest version...");

        try
        {
            UpdateCheckResult result = await _updateService.CheckForUpdateAsync(AppVersion);
            UpdateStatusText = result.StatusMessage;
            _availableUpdateDownloadUrl = result.DownloadUrl;
            _availableUpdateChecksumUrl = result.ChecksumUrl;
            _availableUpdateReleaseUrl = result.ReleasePageUrl;

            if (result.Success && result.UpdateAvailable)
            {
                AvailableUpdateVersion = result.LatestVersion;
                HasAvailableUpdate = true;
                _logService.Ok("Updater", $"New version available: {result.LatestVersion}");
                ShowToast("Update Available", $"QuickFind {result.LatestVersion} is ready to install.", ToastSeverity.Success);
            }
            else if (result.Success)
            {
                HasAvailableUpdate = false;
                AvailableUpdateVersion = null;
                _logService.Info("Updater", result.StatusMessage);
                ShowToast("Up to Date", result.StatusMessage, ToastSeverity.Info);
            }
            else
            {
                _logService.Warn("Updater", result.StatusMessage);
                ShowToast("Update Check", result.StatusMessage, ToastSeverity.Warning);
            }
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }

    [RelayCommand]
    private void OpenExternalUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        try
        {
            _shellService.OpenUrl(url);
        }
        catch (Exception ex)
        {
            ShowToast("Open Link Failed", ex.Message, ToastSeverity.Error);
        }
    }

    [RelayCommand]
    private void OpenAppFolder()
    {
        try
        {
            _shellService.OpenFile(AppFolder);
        }
        catch (Exception ex)
        {
            ShowToast("Open Folder Failed", ex.Message, ToastSeverity.Error);
        }
    }

    [RelayCommand]
    private void DismissToast(Guid toastId)
    {
        ToastMessage? existing = Toasts.FirstOrDefault(t => t.Id == toastId);
        if (existing != null)
        {
            Toasts.Remove(existing);
        }
    }

    public void ShowToast(string title, string message, ToastSeverity severity)
    {
        var toast = new ToastMessage(Guid.NewGuid(), title, message, severity);

        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed)
            {
                return;
            }

            while (Toasts.Count >= 4)
            {
                Toasts.RemoveAt(0);
            }

            Toasts.Add(toast);
            _ = AutoDismissToastAsync(toast.Id);
        });
    }

    private async Task AutoDismissToastAsync(Guid toastId)
    {
        await Task.Delay(3400);
        Dispatcher.UIThread.Post(() =>
        {
            if (!_disposed)
            {
                DismissToast(toastId);
            }
        });
    }

    public void Dispose()
    {
        _disposed = true;
        _searchDebounceCts?.Cancel();
        _searchDebounceCts?.Dispose();
        _previewCts?.Cancel();
        _previewCts?.Dispose();
        ClearPreview();
        _indexService.StatusChanged -= OnIndexStatusChanged;
        _indexService.LogEmitted -= OnIndexLogEmitted;
        _logService.EntryAdded -= OnLogEntryAdded;
        _indexService.Dispose();
    }
}
