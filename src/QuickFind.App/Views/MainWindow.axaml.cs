using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform;
using QuickFind.App.ViewModels;
using QuickFind.Core.Models;

namespace QuickFind.App.Views;

/// <summary>
/// Code-behind MainWindow untuk kontrol frameless header, shortcut keyboard,
/// pemulihan geometri jendela terhadap monitor aktif, dan clipboard.
/// </summary>
public partial class MainWindow : Window
{
    private double _savedPreviewWidth = 350;
    private double _savedLogsHeight = 170;
    private double _normalWidth = 1220;
    private double _normalHeight = 760;
    private PixelPoint? _normalPosition;
    private bool _restoreMaximizedOnOpen;
    private bool _wasMaximizedBeforeMinimize;
    private MainWindowViewModel? _hookedVm;

    public MainWindow()
    {
        InitializeComponent();

        Opened += MainWindow_OnOpened;
        Closing += MainWindow_OnClosing;
        PositionChanged += MainWindow_OnPositionChanged;
        TitleBarDragArea.PointerPressed += TitleBarDragArea_OnPointerPressed;
        MinimizeButton.Click += (_, _) => WindowState = WindowState.Minimized;
        MaximizeButton.Click += (_, _) => ToggleMaximize();
        CloseButton.Click += (_, _) => Close();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_hookedVm != null)
        {
            _hookedVm.PropertyChanged -= ViewModel_OnPropertyChanged;
            _hookedVm.Logs.CollectionChanged -= Logs_OnCollectionChanged;
            _hookedVm = null;
        }

        if (DataContext is MainWindowViewModel vm)
        {
            _hookedVm = vm;
            vm.PropertyChanged += ViewModel_OnPropertyChanged;
            vm.Logs.CollectionChanged += Logs_OnCollectionChanged;

            // Pulihkan ukuran, posisi tervalidasi monitor aktif, status maximize, dan tata letak panel
            WindowStateData saved = vm.GetSavedWindowState();
            _normalWidth = Math.Clamp(saved.Width, MinWidth, 3840);
            _normalHeight = Math.Clamp(saved.Height, MinHeight, 2160);
            _savedPreviewWidth = Math.Clamp(saved.PreviewWidth, 240, 640);
            _savedLogsHeight = Math.Clamp(saved.LogsHeight, 110, 360);

            Width = _normalWidth;
            Height = _normalHeight;
            LogsDrawerBorder.Height = _savedLogsHeight;
            ApplyPreviewColumnState(vm.IsPreviewVisible);

            if (saved.X.HasValue && saved.Y.HasValue && IsPositionOnAnyScreen(saved.X.Value, saved.Y.Value))
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Position = new PixelPoint(saved.X.Value, saved.Y.Value);
                _normalPosition = Position;
            }
            else
            {
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            if (saved.IsMaximized)
            {
                _restoreMaximizedOnOpen = true;
                WindowState = WindowState.Maximized;
                OnWindowStateChanged(WindowState.Maximized);
            }
        }
    }

    private bool IsPositionOnAnyScreen(int x, int y)
    {
        try
        {
            IReadOnlyList<Screen>? screens = Screens?.All;
            if (screens is null || screens.Count == 0)
            {
                return x > -2000 && y > -2000;
            }

            // Pastikan minimal sudut kiri-atas jendela berada di area kerja monitor aktif
            var anchor = new PixelPoint(x + 80, y + 40);
            for (int i = 0; i < screens.Count; i++)
            {
                if (screens[i].WorkingArea.Contains(anchor))
                {
                    return true;
                }
            }

            return false;
        }
        catch
        {
            return x > -2000 && y > -2000;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == WindowStateProperty && change.NewValue is WindowState state)
        {
            if (state != WindowState.Minimized)
            {
                _wasMaximizedBeforeMinimize = state == WindowState.Maximized;
            }

            OnWindowStateChanged(state);
        }
        else if (change.Property == BoundsProperty && WindowState == WindowState.Normal)
        {
            Rect rect = Bounds;
            if (rect.Width >= MinWidth && rect.Height >= MinHeight)
            {
                _normalWidth = rect.Width;
                _normalHeight = rect.Height;
            }
        }
    }

    private void MainWindow_OnPositionChanged(object? sender, PixelPointEventArgs e)
    {
        if (WindowState == WindowState.Normal)
        {
            _normalPosition = e.Point;
        }
    }

    private async void MainWindow_OnOpened(object? sender, EventArgs e)
    {
        if (_restoreMaximizedOnOpen && WindowState != WindowState.Maximized)
        {
            WindowState = WindowState.Maximized;
            OnWindowStateChanged(WindowState.Maximized);
        }

        if (DataContext is MainWindowViewModel vm)
        {
            vm.CopyToClipboardHandler = async text =>
            {
                IClipboard? clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
                if (clipboard != null)
                {
                    await clipboard.SetTextAsync(text);
                }
            };
            vm.CloseApplicationHandler = Close;
            vm.FocusSearchBoxHandler = () => SearchBox.Focus();
            vm.ResetResultsScrollHandler = () =>
            {
                if (vm.Results.Count > 0)
                {
                    ResultsGrid.ScrollIntoView(vm.Results[0], null);
                }
            };

            ApplyPreviewColumnState(vm.IsPreviewVisible);
            SearchBox.Focus();
            await vm.InitializeAsync();
        }
    }

    private void MainWindow_OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            if (vm.IsPreviewVisible)
            {
                double currentWidth = PreviewPanelBorder.Bounds.Width;
                if (currentWidth >= 240)
                {
                    _savedPreviewWidth = currentWidth;
                }
            }

            if (vm.IsLogsVisible && LogsDrawerBorder.Bounds.Height >= 110)
            {
                _savedLogsHeight = LogsDrawerBorder.Bounds.Height;
            }

            PixelPoint? posToSave = WindowState == WindowState.Normal
                ? Position
                : _normalPosition;

            vm.SaveWindowLayout(
                WindowState == WindowState.Maximized,
                WindowState == WindowState.Normal ? Width : _normalWidth,
                WindowState == WindowState.Normal ? Height : _normalHeight,
                posToSave?.X,
                posToSave?.Y,
                _savedPreviewWidth,
                _savedLogsHeight);
        }
    }

    private void Logs_OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add && LogsDrawerBorder.IsVisible)
        {
            LogsScroller.ScrollToEnd();
        }
    }

    private void ViewModel_OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.IsPreviewVisible) &&
            DataContext is MainWindowViewModel vm)
        {
            ApplyPreviewColumnState(vm.IsPreviewVisible);
        }
    }

    private void ApplyPreviewColumnState(bool isVisible)
    {
        if (WorkspaceGrid.ColumnDefinitions.Count < 3)
        {
            return;
        }

        ColumnDefinition splitterColumn = WorkspaceGrid.ColumnDefinitions[1];
        ColumnDefinition previewColumn = WorkspaceGrid.ColumnDefinitions[2];

        if (isVisible)
        {
            splitterColumn.Width = new GridLength(4, GridUnitType.Pixel);
            previewColumn.MinWidth = 240;
            previewColumn.MaxWidth = 640;
            previewColumn.Width = new GridLength(Math.Clamp(_savedPreviewWidth, 240, 640), GridUnitType.Pixel);
        }
        else
        {
            double currentWidth = PreviewPanelBorder.Bounds.Width;
            if (currentWidth >= 240)
            {
                _savedPreviewWidth = Math.Clamp(currentWidth, 240, 640);
            }

            previewColumn.MinWidth = 0;
            previewColumn.MaxWidth = 0;
            previewColumn.Width = new GridLength(0, GridUnitType.Pixel);
            splitterColumn.Width = new GridLength(0, GridUnitType.Pixel);
        }
    }

    /// <summary>
    /// Memulihkan dan mengaktifkan jendela ke depan ketika instance kedua dicegah terbuka.
    /// </summary>
    public void RestoreAndActivate()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = _wasMaximizedBeforeMinimize ? WindowState.Maximized : WindowState.Normal;
        }

        Show();
        Activate();
        Topmost = true;
        Topmost = false;
        SearchBox.Focus();
    }

    private void TitleBarDragArea_OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            if (e.ClickCount == 2)
            {
                ToggleMaximize();
            }
            else
            {
                BeginMoveDrag(e);
            }
        }
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void OnWindowStateChanged(WindowState state)
    {
        bool isMax = state == WindowState.Maximized;
        MaximizeIcon.IsVisible = !isMax;
        RestoreIcon.IsVisible = isMax;
    }

    private void ResultsGrid_OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.OpenSelectedCommand.Execute(null);
        }
    }

    private void FolderBrowserList_OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && vm.SelectedBrowserFolder != null)
        {
            vm.NavigateFolderBrowserCommand.Execute(vm.SelectedBrowserFolder.FullPath);
        }
    }

    private void FolderBrowserPathBox_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is MainWindowViewModel vm)
        {
            vm.NavigateFolderBrowserCommand.Execute(vm.FolderBrowserPath);
            e.Handled = true;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        if (vm.IsAboutModalOpen)
        {
            if (e.Key == Key.Escape)
            {
                vm.CloseAboutModalCommand.Execute(null);
                e.Handled = true;
            }

            return;
        }

        if (vm.IsFolderModalOpen)
        {
            if (e.Key == Key.Escape)
            {
                vm.CancelFolderModalCommand.Execute(null);
                e.Handled = true;
            }

            return;
        }

        if (vm.IsDeleteModalOpen)
        {
            if (e.Key == Key.Escape)
            {
                vm.CancelDeleteCommand.Execute(null);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                vm.ConfirmDeleteCommand.Execute(null);
                e.Handled = true;
            }

            return;
        }

        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);

        if (ctrl && (e.Key == Key.F || e.Key == Key.L))
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.P)
        {
            vm.TogglePreviewCommand.Execute(null);
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.J)
        {
            vm.ToggleLogsCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.F1)
        {
            if (vm.IsAboutModalOpen)
            {
                vm.CloseAboutModalCommand.Execute(null);
            }
            else
            {
                vm.OpenAboutModalCommand.Execute(null);
            }

            e.Handled = true;
        }
        else if (e.Key == Key.F5)
        {
            vm.ReindexCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            vm.ClearSearchCommand.Execute(null);
            SearchBox.Focus();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.Enter && vm.HasSelectedItem)
        {
            vm.OpenInExplorerCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && !SearchBox.IsFocused && vm.HasSelectedItem)
        {
            vm.OpenSelectedCommand.Execute(null);
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.C && !SearchBox.IsFocused && vm.HasSelectedItem)
        {
            vm.CopyPathCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && !SearchBox.IsFocused && vm.HasSelectedItem)
        {
            vm.RequestDeleteCommand.Execute(null);
            e.Handled = true;
        }
    }
}
