using System.Collections.ObjectModel;
using System.Reflection;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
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
/// ViewModel utama QuickFind yang mengatur pencarian ter-debounce, preview, tema, toast, dan aksi berkas.
/// </summary>
public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly HybridIndexService _indexService = new();
    private readonly SearchEngine _searchEngine = new();
    private readonly WindowsShellService _shellService = new();
    private readonly FilePreviewService _previewService = new();
    private readonly FileIconService _iconService = new();
    private readonly GitHubUpdateService _updateService = new();
    private readonly AppSettings _settings;

    private CancellationTokenSource? _searchDebounceCts;
    private CancellationTokenSource? _previewCts;
    private bool _disposed;

    public MainWindowViewModel()
    {
        _settings = SettingsStore.Load();
        _currentThemeMode = _settings.Theme;
        _isPreviewVisible = _settings.IsPreviewVisible;
        IsAdmin = _indexService.IsAdministrator;
        IndexModeBadge = IsAdmin ? "NTFS MFT" : "Standard";
        AppLogoImage = _iconService.LoadSvgByName("zed");

        IReadOnlyList<string> drives = HybridIndexService.GetAvailableDrives();
        AvailableDrives = new ObservableCollection<string>(new[] { "All Drives" }.Concat(drives));
        BrowserDrives = new ObservableCollection<string>(drives);
        _selectedDrive = "All Drives";

        Version? asmVer = Assembly.GetEntryAssembly()?.GetName().Version;
        AppVersion = asmVer != null
            ? $"v{asmVer.Major}.{asmVer.Minor}.{Math.Max(0, asmVer.Build)}"
            : "v1.0.0";
        _updateStatusText = $"QuickFind {AppVersion} · Click to check GitHub releases";

        _indexService.StatusChanged += OnIndexStatusChanged;
        ApplyThemeVariant(_currentThemeMode);
    }

    public Func<string, Task>? CopyToClipboardHandler { get; set; }
    public Action? CloseApplicationHandler { get; set; }
    public Action? FocusSearchBoxHandler { get; set; }

    public IImage? AppLogoImage { get; }

    public ObservableCollection<FileItemViewModel> Results { get; } = [];
    public ObservableCollection<ToastMessage> Toasts { get; } = [];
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
    [NotifyPropertyChangedFor(nameof(IsSearchIdle))]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private bool _useRegex;

    [ObservableProperty]
    private bool _caseSensitive;

    [ObservableProperty]
    private bool _matchFullPath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearchIdle))]
    private FileCategory _selectedCategory = FileCategory.All;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearchIdle))]
    private string _extensionFilter = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearchIdle))]
    private int _selectedSizeIndex;

    [ObservableProperty]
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
    private bool _isFolderModalOpen;

    [ObservableProperty]
    private string _folderBrowserPath = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFolderBrowserError))]
    private string? _folderBrowserError;

    [ObservableProperty]
    private FolderNodeItem? _selectedBrowserFolder;

    [ObservableProperty]
    private bool _isPreviewVisible;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSystemTheme))]
    [NotifyPropertyChangedFor(nameof(IsDarkTheme))]
    [NotifyPropertyChangedFor(nameof(IsLightTheme))]
    [NotifyPropertyChangedFor(nameof(ThemeTooltip))]
    private ThemeMode _currentThemeMode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedItem))]
    private FileItemViewModel? _selectedItem;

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
    private string? _availableUpdateReleaseUrl;

    public string AppVersion { get; }
    public string AppDeveloper => "AKZ Team";
    public string AppEmail => "aozora@botsec.dev";
    public string AppWebsite => "https://botsec.dev";
    public string AppTelegram => "https://t.me/AozoraKZ";
    public string AppGitHubRepo => GitHubUpdateService.RepoUrl;
    public string AppLicense => "MIT License (Copyright © 2026 AKZ Team)";
    public string AppBuiltWith => "C# + .NET 10 + Avalonia UI 11";
    public string AppFolder => AppContext.BaseDirectory.TrimEnd('\\');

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

    // Memilih drive atau folder saja hanya mengatur cakupan pencarian, tidak langsung menampilkan seluruh isinya
    public bool IsSearchIdle =>
        string.IsNullOrWhiteSpace(SearchText) &&
        SelectedCategory == FileCategory.All &&
        string.IsNullOrWhiteSpace(ExtensionFilter) &&
        SelectedSizeIndex == 0 &&
        SelectedDateIndex == 0;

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

    public bool IsSystemTheme => CurrentThemeMode == ThemeMode.System;
    public bool IsDarkTheme => CurrentThemeMode == ThemeMode.Dark;
    public bool IsLightTheme => CurrentThemeMode == ThemeMode.Light;

    public string ThemeTooltip => CurrentThemeMode switch
    {
        ThemeMode.System => "Theme: System (Click to switch)",
        ThemeMode.Dark => "Theme: Dark (Click to switch)",
        ThemeMode.Light => "Theme: Light (Click to switch)",
        _ => "Switch Theme"
    };

    public AppSettings GetSavedSettings() => _settings;

    public void SaveWindowLayout(bool isMaximized, double width, double height, double previewWidth)
    {
        _settings.IsMaximized = isMaximized;
        _settings.WindowWidth = Math.Max(860, width);
        _settings.WindowHeight = Math.Max(540, height);
        _settings.PreviewWidth = Math.Clamp(previewWidth, 240, 640);
        SettingsStore.Save(_settings);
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
        _settings.IsPreviewVisible = value;
        SettingsStore.Save(_settings);

        if (value)
        {
            _ = LoadPreviewForSelectedAsync();
        }
        else
        {
            ClearPreview();
        }
    }

    partial void OnSelectedItemChanged(FileItemViewModel? value)
    {
        if (IsPreviewVisible)
        {
            _ = LoadPreviewForSelectedAsync();
        }
    }

    private void OnIndexStatusChanged(object? sender, IndexStatusEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed)
            {
                return;
            }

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

            if (!e.IsIndexing || e.Mode == IndexMode.Cache)
            {
                TriggerDebouncedSearch(immediate: true);
            }
        });
    }

    private void TriggerDebouncedSearch(bool immediate = false)
    {
        _searchDebounceCts?.Cancel();
        _searchDebounceCts?.Dispose();
        var cts = new CancellationTokenSource();
        _searchDebounceCts = cts;
        CancellationToken ct = cts.Token;

        _ = RunSearchAsync(immediate ? 0 : 60, ct);
    }

    private async Task RunSearchAsync(int delayMs, CancellationToken ct)
    {
        try
        {
            if (delayMs > 0)
            {
                await Task.Delay(delayMs, ct);
            }

            // Jangan tampilkan hasil apa pun ketika kotak pencarian dan semua filter masih kosong
            if (IsSearchIdle)
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (ct.IsCancellationRequested || _disposed)
                    {
                        return;
                    }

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
                IImage? svg = _iconService.GetSvgIcon(entry);
                Geometry? fallback = svg == null ? _iconService.GetFallbackGeometry(entry) : null;
                viewItems.Add(new FileItemViewModel(entry, svg, fallback));
            }

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (ct.IsCancellationRequested || _disposed)
                {
                    return;
                }

                RegexError = result.ErrorMessage;
                Results.Clear();
                foreach (FileItemViewModel vm in viewItems)
                {
                    Results.Add(vm);
                }

                HasNoMatches = Results.Count == 0 && string.IsNullOrEmpty(result.ErrorMessage);
                MatchSummaryText = result.TotalMatches > result.Items.Count
                    ? $"Showing {result.Items.Count:N0} of {result.TotalMatches:N0} matches"
                    : $"{result.TotalMatches:N0} matches";
                ElapsedText = $"{result.ElapsedMs:0.0} ms";

                SelectedItem = Results.FirstOrDefault();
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

            Bitmap? oldBitmap = PreviewBitmap;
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
        Bitmap? old = PreviewBitmap;
        PreviewBitmap = null;
        PreviewData = null;
        old?.Dispose();
    }

    [RelayCommand]
    private void CycleTheme()
    {
        CurrentThemeMode = CurrentThemeMode switch
        {
            ThemeMode.System => ThemeMode.Dark,
            ThemeMode.Dark => ThemeMode.Light,
            ThemeMode.Light => ThemeMode.System,
            _ => ThemeMode.Dark
        };

        ApplyThemeVariant(CurrentThemeMode);
        _settings.Theme = CurrentThemeMode;
        SettingsStore.Save(_settings);

        ShowToast("Theme Updated", $"Switched to {CurrentThemeMode} theme.", ToastSeverity.Info);
    }

    private static void ApplyThemeVariant(ThemeMode mode)
    {
        if (Application.Current == null)
        {
            return;
        }

        Application.Current.RequestedThemeVariant = mode switch
        {
            ThemeMode.Dark => ThemeVariant.Dark,
            ThemeMode.Light => ThemeVariant.Light,
            _ => ThemeVariant.Default
        };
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
        }
        catch (Exception ex)
        {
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
        }
        catch (Exception ex)
        {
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

                ShowToast("Moved to Recycle Bin", item.Name, ToastSeverity.Success);
            }
            else
            {
                ShowToast("Delete Failed", $"Could not move '{item.Name}' to Recycle Bin.", ToastSeverity.Error);
            }
        }
        catch (Exception ex)
        {
            ShowToast("Delete Error", ex.Message, ToastSeverity.Error);
        }
    }

    [RelayCommand]
    private async Task ReindexAsync()
    {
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
            Program.ReleaseSingleInstance();
            CloseApplicationHandler?.Invoke();
        }
        else
        {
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

        // Jika pembaruan sudah ditemukan, unduh .exe baru lalu ganti & restart aplikasi portable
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

            string stagedExe = Path.Combine(Path.GetTempPath(), $"QuickFind.update.{Environment.ProcessId}.exe");
            IsDownloadingUpdate = true;
            UpdateDownloadProgress = 0;
            UpdateStatusText = $"Downloading {AvailableUpdateVersion}...";

            try
            {
                var progress = new Progress<double>(pct =>
                {
                    UpdateDownloadProgress = pct;
                    UpdateStatusText = $"Downloading {AvailableUpdateVersion}... {pct:0}%";
                });

                await _updateService.DownloadUpdateAsync(_availableUpdateDownloadUrl, stagedExe, progress);
                UpdateStatusText = "Applying update and restarting QuickFind...";

                Program.ReleaseSingleInstance();
                _updateService.LaunchPortableUpdateAndRestart(stagedExe, currentExe, Environment.ProcessId);
                CloseApplicationHandler?.Invoke();
            }
            catch (Exception ex)
            {
                IsDownloadingUpdate = false;
                UpdateStatusText = $"Download failed: {ex.Message}";
                ShowToast("Update Failed", ex.Message, ToastSeverity.Error);
            }

            return;
        }

        IsCheckingUpdate = true;
        UpdateStatusText = "Checking GitHub for updates...";

        try
        {
            UpdateCheckResult result = await _updateService.CheckForUpdateAsync(AppVersion);
            UpdateStatusText = result.StatusMessage;
            _availableUpdateDownloadUrl = result.DownloadUrl;
            _availableUpdateReleaseUrl = result.ReleasePageUrl;

            if (result.Success && result.UpdateAvailable)
            {
                AvailableUpdateVersion = result.LatestVersion;
                HasAvailableUpdate = true;
                ShowToast("Update Available", $"QuickFind {result.LatestVersion} is ready to install.", ToastSeverity.Success);
            }
            else if (result.Success)
            {
                HasAvailableUpdate = false;
                AvailableUpdateVersion = null;
                ShowToast("Up to Date", result.StatusMessage, ToastSeverity.Info);
            }
            else
            {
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

            // Batasi maksimal 4 toast aktif agar tampilan tetap rapi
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
        _indexService.Dispose();
    }
}
