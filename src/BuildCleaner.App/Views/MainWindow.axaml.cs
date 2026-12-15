using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using BuildCleaner.App.ViewModels;
using BuildCleaner.Core.Models;
using BuildCleaner.Core.Scanning;
using BuildCleaner.Core.Storage;
using BuildCleaner.Core.Updates;
using CoreModels = BuildCleaner.Core.Models;

namespace BuildCleaner.App.Views;

public partial class MainWindow : Window
{
    private readonly PortableStorage _storage;
    private readonly MainWindowViewModel _viewModel;
    private bool _isRestoringWindowState;

    public MainWindow()
        : this(new PortableStorage(), new ScanRegistry(), null, new GitHubUpdateService())
    {
    }

    public MainWindow(
        PortableStorage storage,
        ScanRegistry registry,
        BuildCacheScanner? scanner,
        GitHubUpdateService updater)
    {
        _storage = storage;
        BuildCacheScanner effectiveScanner = scanner ?? new BuildCacheScanner(registry);
        _viewModel = new MainWindowViewModel(_storage, registry, effectiveScanner, updater);
        DataContext = _viewModel;

        InitializeComponent();
        ApplySavedWindowState();

        PositionChanged += OnWindowBoundsChanged;
        SizeChanged += OnWindowBoundsChanged;
        Closing += OnWindowClosing;
        Opened += OnWindowOpened;
    }

    private void ApplySavedWindowState()
    {
        _isRestoringWindowState = true;
        try
        {
            CoreModels.WindowState saved = _storage.LoadWindowState();
            Width = Math.Max(MinWidth, saved.Width);
            Height = Math.Max(MinHeight, saved.Height);
            if (saved.X.HasValue &&
                saved.Y.HasValue &&
                IsSavedPositionVisible(saved.X.Value, saved.Y.Value))
            {
                Position = new Avalonia.PixelPoint(saved.X.Value, saved.Y.Value);
            }
            else
            {
                WindowStartupLocation = Avalonia.Controls.WindowStartupLocation.CenterScreen;
            }

            if (saved.Maximized)
            {
                WindowState = Avalonia.Controls.WindowState.Maximized;
            }
        }
        finally
        {
            _isRestoringWindowState = false;
        }
    }

    private bool IsSavedPositionVisible(int x, int y)
    {
        const int visibleTitleBarWidth = 120;
        const int visibleTitleBarHeight = 40;

        foreach (var screen in Screens.All)
        {
            var area = screen.WorkingArea;
            int maxX = area.X + area.Width - visibleTitleBarWidth;
            int maxY = area.Y + area.Height - visibleTitleBarHeight;
            if (x >= area.X && x <= maxX && y >= area.Y && y <= maxY)
            {
                return true;
            }
        }

        return false;
    }

    private void SaveCurrentWindowState()
    {
        if (_isRestoringWindowState)
        {
            return;
        }

        bool isMax = WindowState == Avalonia.Controls.WindowState.Maximized;
        CoreModels.WindowState current = _storage.LoadWindowState();
        current.Maximized = isMax;

        if (!isMax && WindowState != Avalonia.Controls.WindowState.Minimized)
        {
            current.Width = Math.Max(MinWidth, Width);
            current.Height = Math.Max(MinHeight, Height);
            current.X = Position.X;
            current.Y = Position.Y;
        }

        _storage.SaveWindowState(current);
    }

    private void OnWindowBoundsChanged(object? sender, EventArgs e) => SaveCurrentWindowState();

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e) => SaveCurrentWindowState();

    private async void OnWindowOpened(object? sender, EventArgs e)
    {
        if (_viewModel.Roots.Count > 0)
        {
            await _viewModel.RunScanAsync(
                _viewModel.Roots.ToList(),
                _viewModel.IncludeNodeModules,
                silentToast: true,
                merge: false);
        }

        if (_viewModel.AutoCheckUpdate)
        {
            await Task.Delay(1500);
            await _viewModel.CheckForUpdatesAsync(silent: true);
        }
    }

    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) =>
        WindowState = Avalonia.Controls.WindowState.Minimized;

    private void OnToggleMaximizeClick(object? sender, RoutedEventArgs e) =>
        WindowState = WindowState == Avalonia.Controls.WindowState.Maximized
            ? Avalonia.Controls.WindowState.Normal
            : Avalonia.Controls.WindowState.Maximized;

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private async void OnAddWorkspaceClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(
                new FolderPickerOpenOptions
                {
                    Title = "Select Workspace Root Folder",
                    AllowMultiple = false
                });

            if (folders.Count > 0)
            {
                string? localPath = folders[0].TryGetLocalPath();
                if (!string.IsNullOrWhiteSpace(localPath))
                {
                    _viewModel.AddWorkspace(localPath);
                }
            }
        }
        catch (Exception ex)
        {
            _viewModel.AppendLog("ERROR", $"Folder picker failed: {ex.Message}");
            _viewModel.PushToast("error", "Could not select folder", ex.Message);
        }
    }

    private void OnRescanClick(object? sender, RoutedEventArgs e) => _viewModel.TriggerScanNow();

    private void OnScanAllClick(object? sender, RoutedEventArgs e) => _viewModel.TriggerScanAll();

    private void OnSelectAllWorkspacesClick(object? sender, RoutedEventArgs e) =>
        _viewModel.SelectRootFilter("ALL");

    private void OnSelectWorkspaceClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string rootPath })
        {
            _viewModel.SelectRootFilter(rootPath);
        }
    }

    private void OnRemoveWorkspaceClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string rootPath })
        {
            _viewModel.RemoveWorkspace(rootPath);
        }
    }

    private void OnToggleCategoryFilterClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string categoryKey })
        {
            _viewModel.ToggleCategoryFilter(categoryKey);
        }
    }

    private void OnSortSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox cb)
        {
            return;
        }

        _viewModel.SortMode = cb.SelectedIndex switch
        {
            1 => CoreModels.SortMode.ModifiedDesc,
            2 => CoreModels.SortMode.PathAsc,
            _ => CoreModels.SortMode.SizeDesc
        };
    }

    private void OnToggleSelectAllClick(object? sender, RoutedEventArgs e) =>
        _viewModel.ToggleSelectAllVisible();

    private void OnRowCheckboxClick(object? sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { Tag: string rowId } box)
        {
            _viewModel.SetRowSelected(rowId, box.IsChecked == true);
        }
    }

    private async void OnCopyPathClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string fullPath } && Clipboard is not null)
        {
            DataTransfer dataTransfer = new();
            dataTransfer.Add(DataTransferItem.CreateText(fullPath));
            await Clipboard.SetDataAsync(dataTransfer);
            _viewModel.PushToast("info", "Copied path", fullPath);
        }
    }

    private void OnOpenExplorerClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string fullPath })
        {
            return;
        }

        try
        {
            if (!Directory.Exists(fullPath))
            {
                _viewModel.PushToast("error", "Folder not found", fullPath);
                return;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{fullPath}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _viewModel.PushToast("error", "Failed to open Explorer", ex.Message);
        }
    }

    private void OnOpenDeleteConfirmClick(object? sender, RoutedEventArgs e) =>
        _viewModel.OpenDeleteConfirmation();

    private void OnCancelDeleteConfirmClick(object? sender, RoutedEventArgs e) =>
        _viewModel.IsConfirmModalOpen = false;

    private async void OnConfirmDeleteClick(object? sender, RoutedEventArgs e) =>
        await _viewModel.ConfirmDeleteAsync();

    private void OnToggleLogsClick(object? sender, RoutedEventArgs e) =>
        _viewModel.IsLogsExpanded = !_viewModel.IsLogsExpanded;

    private void OnDismissToastClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string toastId })
        {
            _viewModel.DismissToast(toastId);
        }
    }

    private void OnOpenAboutClick(object? sender, RoutedEventArgs e) =>
        _viewModel.IsAboutModalOpen = true;

    private void OnCloseAboutClick(object? sender, RoutedEventArgs e) =>
        _viewModel.IsAboutModalOpen = false;

    private async void OnCheckUpdateClick(object? sender, RoutedEventArgs e) =>
        await _viewModel.CheckForUpdatesAsync(silent: false);

    private async void OnInstallUpdateClick(object? sender, RoutedEventArgs e) =>
        await _viewModel.DownloadAndInstallUpdateAsync(() => Close());

    private void OnOpenGitHubProfileClick(object? sender, RoutedEventArgs e) =>
        OpenBrowserUrl("https://github.com/aozora-kenzu");

    private void OnOpenTelegramClick(object? sender, RoutedEventArgs e) =>
        OpenBrowserUrl("https://t.me/AozoraKZ");

    private void OpenBrowserUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _viewModel.PushToast("error", "Failed to open link", ex.Message);
        }
    }
}
