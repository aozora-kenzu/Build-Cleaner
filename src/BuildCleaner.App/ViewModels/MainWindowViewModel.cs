using System.Collections.ObjectModel;
using Avalonia.Threading;
using BuildCleaner.Core.Formatting;
using BuildCleaner.Core.Models;
using BuildCleaner.Core.Scanning;
using BuildCleaner.Core.Security;
using BuildCleaner.Core.Storage;
using BuildCleaner.Core.Updates;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BuildCleaner.App.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly PortableStorage _storage;
    private readonly ScanRegistry _registry;
    private readonly BuildCacheScanner _scanner;
    private readonly GitHubUpdateService _updater;

    private List<CacheItem> _allItems = [];
    private HashSet<string> _selectedIds = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _scanCts;
    private bool _isLoadingSettings = true;

    [ObservableProperty]
    private string _appVersion = "2.0.0";

    [ObservableProperty]
    private string _activeRootFilter = "ALL";

    [ObservableProperty]
    private string _activeCategoryFilter = "ALL";

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private SortMode _sortMode = SortMode.SizeDesc;

    [ObservableProperty]
    private bool _includeNodeModules;

    [ObservableProperty]
    private bool _useRecycleBin = true;

    [ObservableProperty]
    private bool _autoCheckUpdate = true;

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private bool _isDeleting;

    [ObservableProperty]
    private bool _isCheckingUpdate;

    [ObservableProperty]
    private bool _isInstallingUpdate;

    [ObservableProperty]
    private bool _isLogsExpanded = true;

    [ObservableProperty]
    private bool _isConfirmModalOpen;

    [ObservableProperty]
    private bool _isAboutModalOpen;

    [ObservableProperty]
    private string _statusBannerText = "Ready";

    [ObservableProperty]
    private string _progressDetailText = string.Empty;

    [ObservableProperty]
    private string _reclaimableSpaceText = "0 B";

    [ObservableProperty]
    private string _reclaimableCountSubText = "0 cache directories";

    [ObservableProperty]
    private string _selectedSpaceText = "0 B";

    [ObservableProperty]
    private string _selectedCountSubText = "0 of 0 selected";

    [ObservableProperty]
    private string _totalFilesText = "0";

    [ObservableProperty]
    private string _scanDurationText = "0 ms";

    [ObservableProperty]
    private string _scanDurationSubText = "Last scan elapsed time";

    [ObservableProperty]
    private string _confirmTitleText = "Confirm Cleanup";

    [ObservableProperty]
    private string _confirmMessageText = string.Empty;

    [ObservableProperty]
    private string _updateStatusSummary = "Not checked yet";

    [ObservableProperty]
    private string _updateActionLabel = "Check for Updates";

    [ObservableProperty]
    private bool _updateAvailable;

    [ObservableProperty]
    private string _updateProgressText = string.Empty;

    private UpdateCheckResult? _latestUpdateResult;

    public ObservableCollection<string> Roots { get; } = [];
    public ObservableCollection<WorkspaceEntryItem> WorkspaceItems { get; } = [];
    public ObservableCollection<CategoryFilterOption> CategoryFilters { get; } = [];
    public ObservableCollection<ScanResultRowItem> VisibleRows { get; } = [];
    public ObservableCollection<string> LogLines { get; } = [];
    public ObservableCollection<ToastNotification> Toasts { get; } = [];

    public string AppFolderPath => _storage.AppDirectory;
    public string DataFolderPath => _storage.DataDirectory;

    public MainWindowViewModel(
        PortableStorage storage,
        ScanRegistry registry,
        BuildCacheScanner scanner,
        GitHubUpdateService updater)
    {
        _storage = storage;
        _registry = registry;
        _scanner = scanner;
        _updater = updater;

        Version? asmVer = typeof(MainWindowViewModel).Assembly.GetName().Version;
        if (asmVer is not null)
        {
            AppVersion = $"{asmVer.Major}.{asmVer.Minor}.{asmVer.Build}";
        }

        CategoryFilters.Add(new CategoryFilterOption { Key = nameof(CacheCategory.RustTauri), Label = "Rust / Tauri", AccentHex = "#d29922" });
        CategoryFilters.Add(new CategoryFilterOption { Key = nameof(CacheCategory.DotNet), Label = ".NET (bin/obj)", AccentHex = "#bc8cff" });
        CategoryFilters.Add(new CategoryFilterOption { Key = nameof(CacheCategory.DotNetArtifacts), Label = ".NET Artifacts", AccentHex = "#58a6ff" });
        CategoryFilters.Add(new CategoryFilterOption { Key = nameof(CacheCategory.JsCache), Label = "JS Cache", AccentHex = "#e3b341" });
        CategoryFilters.Add(new CategoryFilterOption { Key = nameof(CacheCategory.PythonCache), Label = "Python Cache", AccentHex = "#3fb950" });
        CategoryFilters.Add(new CategoryFilterOption { Key = nameof(CacheCategory.NodeModules), Label = "node_modules", AccentHex = "#f85149" });

        PortableSettings settings = _storage.LoadSettings();
        IncludeNodeModules = settings.IncludeNodeModules;
        UseRecycleBin = settings.UseRecycleBin;
        SortMode = settings.SortMode;
        AutoCheckUpdate = settings.AutoCheckUpdate;

        foreach (string r in settings.Workspaces)
        {
            if (!string.IsNullOrWhiteSpace(r))
            {
                Roots.Add(r);
            }
        }

        _isLoadingSettings = false;
        RebuildWorkspaceList();
        RefreshView();
        AppendLog("INFO", $"Portable data initialized at {_storage.DataDirectory}");
    }

    partial void OnSearchQueryChanged(string value) => RefreshView();
    partial void OnIncludeNodeModulesChanged(bool value)
    {
        if (_isLoadingSettings)
        {
            return;
        }

        PersistSettings();
        if (Roots.Count > 0)
        {
            _ = RunScanAsync(Roots.ToList(), value, silentToast: true, merge: false);
        }
    }

    partial void OnSortModeChanged(SortMode value)
    {
        PersistSettings();
        RefreshView();
    }

    partial void OnUseRecycleBinChanged(bool value) => PersistSettings();
    partial void OnAutoCheckUpdateChanged(bool value) => PersistSettings();

    public void AppendLog(string level, string rawMessage)
    {
        string safeMessage = SecretVault.RedactSecrets(rawMessage);
        _storage.AppendLog(level, safeMessage);

        void AddLine()
        {
            string stamp = DateTime.Now.ToString("HH:mm:ss");
            LogLines.Add($"[{stamp}] [{level}] {safeMessage}");
            while (LogLines.Count > 400)
            {
                LogLines.RemoveAt(0);
            }
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            AddLine();
        }
        else
        {
            Dispatcher.UIThread.Post(AddLine);
        }
    }

    public void PushToast(string variant, string title, string? description = null)
    {
        void Show()
        {
            var toast = new ToastNotification(
                Guid.NewGuid().ToString("N"),
                variant,
                title,
                description);
            Toasts.Add(toast);
            while (Toasts.Count > 3)
            {
                Toasts.RemoveAt(0);
            }

            _ = Task.Run(async () =>
            {
                await Task.Delay(4200);
                Dispatcher.UIThread.Post(() => Toasts.Remove(toast));
            });
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            Show();
        }
        else
        {
            Dispatcher.UIThread.Post(Show);
        }
    }

    public void DismissToast(string id)
    {
        ToastNotification? found = Toasts.FirstOrDefault(t => t.Id == id);
        if (found is not null)
        {
            Toasts.Remove(found);
        }
    }

    public void AddWorkspace(string folderPath)
    {
        string clean = PathNormalizer.StripTrailingSeparators(folderPath);
        if (string.IsNullOrWhiteSpace(clean))
        {
            return;
        }

        if (Roots.Any(r => string.Equals(PathNormalizer.NormalizeKey(r), PathNormalizer.NormalizeKey(clean), StringComparison.Ordinal)))
        {
            PushToast("info", "Workspace already added", clean);
            return;
        }

        Roots.Add(clean);
        ActiveRootFilter = "ALL";
        PersistSettings();
        RebuildWorkspaceList();
        AppendLog("INFO", $"Added workspace: {clean}");
        PushToast("success", "Workspace added", clean);
        _ = RunScanAsync(Roots.ToList(), IncludeNodeModules, silentToast: true, merge: false);
    }

    public void RemoveWorkspace(string targetRoot)
    {
        string targetKey = PathNormalizer.NormalizeKey(targetRoot);
        string? existing = Roots.FirstOrDefault(r =>
            string.Equals(PathNormalizer.NormalizeKey(r), targetKey, StringComparison.Ordinal));
        if (existing is null)
        {
            return;
        }

        Roots.Remove(existing);
        if (string.Equals(PathNormalizer.NormalizeKey(ActiveRootFilter), targetKey, StringComparison.Ordinal))
        {
            ActiveRootFilter = "ALL";
        }

        List<CacheItem> removedItems = _allItems
            .Where(i => string.Equals(PathNormalizer.NormalizeKey(i.Root), targetKey, StringComparison.Ordinal))
            .ToList();

        _allItems = _allItems
            .Where(i => !string.Equals(PathNormalizer.NormalizeKey(i.Root), targetKey, StringComparison.Ordinal))
            .ToList();

        foreach (CacheItem rem in removedItems)
        {
            _selectedIds.Remove(rem.Id);
            _registry.RemoveTarget(rem.FullPath);
        }

        PersistSettings();
        RebuildWorkspaceList();
        RefreshView();
        AppendLog("INFO", $"Removed workspace: {existing}");
        PushToast("info", "Workspace removed", existing);
    }

    public void SelectRootFilter(string rootKey)
    {
        if (string.Equals(rootKey, "ALL", StringComparison.OrdinalIgnoreCase))
        {
            ActiveRootFilter = "ALL";
        }
        else if (string.Equals(PathNormalizer.NormalizeKey(ActiveRootFilter), PathNormalizer.NormalizeKey(rootKey), StringComparison.Ordinal) && Roots.Count > 1)
        {
            ActiveRootFilter = "ALL";
        }
        else
        {
            ActiveRootFilter = PathNormalizer.StripTrailingSeparators(rootKey);
        }

        RebuildWorkspaceList();
        RefreshView();
    }

    public void ToggleCategoryFilter(string categoryKey)
    {
        ActiveCategoryFilter = string.Equals(ActiveCategoryFilter, categoryKey, StringComparison.OrdinalIgnoreCase)
            ? "ALL"
            : categoryKey;

        foreach (CategoryFilterOption opt in CategoryFilters)
        {
            opt.IsSelected = string.Equals(opt.Key, ActiveCategoryFilter, StringComparison.OrdinalIgnoreCase);
        }

        RefreshView();
    }

    public void TriggerScanNow()
    {
        if (Roots.Count == 0 || IsScanning)
        {
            return;
        }

        bool isSingleRoot = !string.Equals(ActiveRootFilter, "ALL", StringComparison.OrdinalIgnoreCase);
        List<string> targetRoots = isSingleRoot
            ? [ActiveRootFilter]
            : Roots.ToList();

        _ = RunScanAsync(targetRoots, IncludeNodeModules, silentToast: false, merge: isSingleRoot);
    }

    public void TriggerScanAll()
    {
        if (Roots.Count == 0 || IsScanning)
        {
            return;
        }

        ActiveRootFilter = "ALL";
        RebuildWorkspaceList();
        _ = RunScanAsync(Roots.ToList(), IncludeNodeModules, silentToast: false, merge: false);
    }

    public async Task RunScanAsync(
        List<string> targetRoots,
        bool includeNm,
        bool silentToast,
        bool merge)
    {
        if (targetRoots.Count == 0)
        {
            if (!merge)
            {
                _allItems = [];
                _selectedIds.Clear();
                ScanDurationText = FormatHelper.FormatDuration(0);
                RefreshView();
            }
            return;
        }

        _scanCts?.Cancel();
        _scanCts = new CancellationTokenSource();
        CancellationToken ct = _scanCts.Token;

        IsScanning = true;
        ProgressDetailText = targetRoots[0];
        StatusBannerText = "Scanning workspaces...";
        AppendLog("INFO", $"Starting {(merge ? "partial" : "full")} scan across {targetRoots.Count} root(s)");

        var progress = new Progress<ScanProgress>(p =>
        {
            ProgressDetailText = p.CurrentPath;
            StatusBannerText = $"Scanning ({p.ScannedDirs} dirs, {p.FoundCount} found)";
        });

        try
        {
            ScanReport report = await Task.Run(
                () => _scanner.ScanRoots(targetRoots, includeNm, progress, ct),
                ct);
            foreach (string warning in report.Warnings)
            {
                AppendLog("WARN", warning);
            }

            if (merge)
            {
                var rescannedKeys = new HashSet<string>(
                    targetRoots.Concat(report.ScannedRoots).Select(PathNormalizer.NormalizeKey),
                    StringComparer.OrdinalIgnoreCase);

                List<CacheItem> previousItems = _allItems;
                _allItems = previousItems
                    .Where(i => !rescannedKeys.Contains(PathNormalizer.NormalizeKey(i.Root)))
                    .Concat(report.Items)
                    .OrderByDescending(i => i.SizeBytes)
                    .ToList();

                foreach (CacheItem old in previousItems)
                {
                    if (rescannedKeys.Contains(PathNormalizer.NormalizeKey(old.Root)))
                    {
                        _selectedIds.Remove(old.Id);
                    }
                }

                foreach (CacheItem fresh in report.Items)
                {
                    if (fresh.Category != CacheCategory.NodeModules)
                    {
                        _selectedIds.Add(fresh.Id);
                    }
                }
            }
            else
            {
                _allItems = report.Items.ToList();
                _selectedIds = _allItems
                    .Where(i => i.Category != CacheCategory.NodeModules)
                    .Select(i => i.Id)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
            }

            ScanDurationText = FormatHelper.FormatDuration(report.DurationMs);
            RebuildWorkspaceList();
            RefreshView();
            AppendLog("INFO", $"Scan finished in {FormatHelper.FormatDuration(report.DurationMs)}: {report.Items.Count} item(s), {FormatHelper.FormatBytes(report.TotalBytes)}");

            if (!silentToast)
            {
                if (report.Warnings.Count > 0)
                {
                    PushToast(
                        "warning",
                        "Scan completed with warnings",
                        $"{report.Warnings.Count} folder(s) could not be read. See the live activity log.");
                }
                else if (report.Items.Count == 0)
                {
                    PushToast("info", "No build caches found", $"Completed in {FormatHelper.FormatDuration(report.DurationMs)}");
                }
                else
                {
                    PushToast(
                        "success",
                        $"Found {report.Items.Count} cache target(s)",
                        $"{FormatHelper.FormatBytes(report.TotalBytes)} reclaimable in {FormatHelper.FormatDuration(report.DurationMs)}");
                }
            }
        }
        catch (OperationCanceledException)
        {
            AppendLog("WARN", "Scan cancelled.");
        }
        catch (Exception ex)
        {
            AppendLog("ERROR", $"Scan failed: {ex.Message}");
            PushToast("error", "Scan failed", ex.Message);
        }
        finally
        {
            IsScanning = false;
            ProgressDetailText = string.Empty;
            RefreshStatusBanner();
        }
    }

    public void SetRowSelected(string rowId, bool selected)
    {
        if (selected)
        {
            _selectedIds.Add(rowId);
        }
        else
        {
            _selectedIds.Remove(rowId);
        }

        ScanResultRowItem? row = VisibleRows.FirstOrDefault(r => string.Equals(r.Id, rowId, StringComparison.OrdinalIgnoreCase));
        if (row is not null && row.IsSelected != selected)
        {
            row.IsSelected = selected;
        }

        UpdateSelectionSummaryOnly();
    }

    public void ToggleSelectAllVisible()
    {
        if (VisibleRows.Count == 0)
        {
            return;
        }

        bool allSelected = VisibleRows.All(r => r.IsSelected);
        foreach (ScanResultRowItem row in VisibleRows)
        {
            row.IsSelected = !allSelected;
            if (allSelected)
            {
                _selectedIds.Remove(row.Id);
            }
            else
            {
                _selectedIds.Add(row.Id);
            }
        }

        UpdateSelectionSummaryOnly();
    }

    public void OpenDeleteConfirmation()
    {
        List<CacheItem> selected = GetSelectedItems();
        if (selected.Count == 0 || IsDeleting || IsScanning)
        {
            return;
        }

        long totalSelBytes = selected.Sum(s => s.SizeBytes);
        string modeDesc = UseRecycleBin
            ? "move selected cache folders to the Windows Recycle Bin"
            : "permanently delete selected cache folders from disk";

        ConfirmTitleText = UseRecycleBin ? "Move to Recycle Bin?" : "Permanently Delete Caches?";
        ConfirmMessageText =
            $"This will {modeDesc}: {selected.Count} folder(s) ({FormatHelper.FormatBytes(totalSelBytes)}). Source code and .git repositories are never touched.";
        IsConfirmModalOpen = true;
    }

    public async Task ConfirmDeleteAsync()
    {
        List<CacheItem> selected = GetSelectedItems();
        IsConfirmModalOpen = false;
        if (selected.Count == 0 || IsDeleting)
        {
            return;
        }

        IsDeleting = true;
        StatusBannerText = $"Cleaning (0/{selected.Count})...";
        AppendLog("INFO", $"Deleting {selected.Count} selected target(s) (RecycleBin={UseRecycleBin})");

        List<DeleteTarget> targets = selected
            .Select(s => new DeleteTarget(s.FullPath, s.SizeBytes))
            .ToList();

        var progress = new Progress<DeleteProgress>(p =>
        {
            ProgressDetailText = p.CurrentPath;
            StatusBannerText = $"Cleaning ({p.Completed}/{p.Total})...";
        });

        try
        {
            DeleteReport report = await Task.Run(
                () => _scanner.DeleteItems(targets, UseRecycleBin, progress));

            var failedSet = new HashSet<string>(
                report.Failed.Select(f => PathNormalizer.NormalizeKey(f.FullPath)),
                StringComparer.OrdinalIgnoreCase);

            var removedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CacheItem row in selected)
            {
                if (!failedSet.Contains(PathNormalizer.NormalizeKey(row.FullPath)))
                {
                    removedIds.Add(row.Id);
                    _selectedIds.Remove(row.Id);
                }
            }

            _allItems = _allItems.Where(i => !removedIds.Contains(i.Id)).ToList();
            RebuildWorkspaceList();
            RefreshView();

            if (report.Failed.Count == 0)
            {
                AppendLog("INFO", $"Cleaned {report.DeletedCount} item(s), freed {FormatHelper.FormatBytes(report.FreedBytes)} in {FormatHelper.FormatDuration(report.DurationMs)}");
                PushToast(
                    "success",
                    $"Cleaned {report.DeletedCount} cache folder(s)",
                    $"Reclaimed {FormatHelper.FormatBytes(report.FreedBytes)} in {FormatHelper.FormatDuration(report.DurationMs)}");
            }
            else
            {
                AppendLog("WARN", $"Partial cleanup: {report.DeletedCount} succeeded, {report.Failed.Count} failed ({report.Failed[0].Reason})");
                PushToast(
                    "warning",
                    $"Cleaned {report.DeletedCount}, {report.Failed.Count} failed",
                    report.Failed[0].Reason);
            }
        }
        catch (Exception ex)
        {
            AppendLog("ERROR", $"Cleanup error: {ex.Message}");
            PushToast("error", "Cleanup failed", ex.Message);
        }
        finally
        {
            IsDeleting = false;
            ProgressDetailText = string.Empty;
            RefreshStatusBanner();
        }
    }

    public async Task CheckForUpdatesAsync(bool silent = false)
    {
        if (IsCheckingUpdate)
        {
            return;
        }

        IsCheckingUpdate = true;
        UpdateStatusSummary = "Checking GitHub Releases...";
        try
        {
            UpdateCheckResult result = await _updater.CheckLatestReleaseAsync(AppVersion);
            _latestUpdateResult = result;
            UpdateAvailable = result.UpdateAvailable;
            UpdateStatusSummary = result.Message;
            UpdateActionLabel = result.UpdateAvailable
                ? $"Download & Restart ({result.LatestVersion})"
                : "Check for Updates";

            if (result.UpdateAvailable && !silent)
            {
                PushToast("info", $"Update {result.LatestVersion} available", result.Message);
            }
            else if (!silent)
            {
                PushToast(
                    result.Status == "error" ? "error" : "info",
                    "Update Check",
                    result.Message);
            }
        }
        catch (Exception ex)
        {
            UpdateStatusSummary = $"Update check failed: {ex.Message}";
            if (!silent)
            {
                PushToast("error", "Update check failed", ex.Message);
            }
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }

    public async Task DownloadAndInstallUpdateAsync(Action requestExitApp)
    {
        if (_latestUpdateResult is null ||
            !_latestUpdateResult.UpdateAvailable ||
            string.IsNullOrWhiteSpace(_latestUpdateResult.AssetUrl) ||
            IsInstallingUpdate)
        {
            return;
        }

        IsInstallingUpdate = true;
        UpdateProgressText = "Preparing download...";

        string stagedExe = Path.Combine(
            _storage.DataDirectory,
            string.IsNullOrWhiteSpace(_latestUpdateResult.AssetName)
                ? "BuildCleaner.update.exe"
                : _latestUpdateResult.AssetName + ".staged.exe");

        var progress = new Progress<UpdateDownloadProgress>(p =>
        {
            UpdateProgressText = $"{p.Message} ({p.Percent}%)";
        });

        try
        {
            await _updater.DownloadAndVerifyAssetAsync(
                _latestUpdateResult.AssetUrl,
                _latestUpdateResult.Sha256Url,
                stagedExe,
                progress);

            string currentExe = Environment.ProcessPath ?? Path.Combine(_storage.AppDirectory, "BuildCleaner.exe");
            AppendLog("INFO", "Launching portable updater helper and restarting...");
            Updates.PortableUpdateRestarter.LaunchReplaceAndRestart(
                currentExe,
                stagedExe,
                _storage.DataDirectory);

            requestExitApp();
        }
        catch (Exception ex)
        {
            IsInstallingUpdate = false;
            UpdateProgressText = $"Update failed: {ex.Message}";
            AppendLog("ERROR", $"Update failed: {ex.Message}");
            PushToast("error", "Update failed", ex.Message);
        }
    }

    private void RebuildWorkspaceList()
    {
        string activeKey = PathNormalizer.NormalizeKey(ActiveRootFilter);
        WorkspaceItems.Clear();

        foreach (string root in Roots)
        {
            string rKey = PathNormalizer.NormalizeKey(root);
            int count = _allItems.Count(i =>
                string.Equals(PathNormalizer.NormalizeKey(i.Root), rKey, StringComparison.Ordinal));
            string folderName = Path.GetFileName(PathNormalizer.StripTrailingSeparators(root));
            if (string.IsNullOrWhiteSpace(folderName))
            {
                folderName = root;
            }

            WorkspaceItems.Add(new WorkspaceEntryItem
            {
                RootPath = root,
                DisplayName = folderName,
                ItemCount = count,
                IsActiveFilter = !string.Equals(ActiveRootFilter, "ALL", StringComparison.OrdinalIgnoreCase) &&
                                 string.Equals(activeKey, rKey, StringComparison.Ordinal)
            });
        }
    }

    private void RefreshView()
    {
        string activeRootKey = PathNormalizer.NormalizeKey(ActiveRootFilter);
        List<CacheItem> rootScoped = string.Equals(ActiveRootFilter, "ALL", StringComparison.OrdinalIgnoreCase)
            ? _allItems
            : _allItems.Where(i =>
                string.Equals(PathNormalizer.NormalizeKey(i.Root), activeRootKey, StringComparison.Ordinal)).ToList();

        long totalBytes = rootScoped.Sum(i => i.SizeBytes);
        long totalFiles = rootScoped.Sum(i => i.FileCount);

        ReclaimableSpaceText = FormatHelper.FormatBytes(totalBytes);
        ReclaimableCountSubText = $"{rootScoped.Count} cache director{(rootScoped.Count == 1 ? "y" : "ies")}";
        TotalFilesText = FormatHelper.FormatCount(totalFiles);

        foreach (CategoryFilterOption opt in CategoryFilters)
        {
            if (Enum.TryParse<CacheCategory>(opt.Key, out CacheCategory cat))
            {
                var matching = rootScoped.Where(i => i.Category == cat).ToList();
                long catBytes = matching.Sum(i => i.SizeBytes);
                opt.UpdateStats(matching.Count, catBytes, FormatHelper.FormatBytes(catBytes));
            }
            opt.IsSelected = string.Equals(opt.Key, ActiveCategoryFilter, StringComparison.OrdinalIgnoreCase);
        }

        string q = (SearchQuery ?? string.Empty).Trim().ToLowerInvariant();
        IEnumerable<CacheItem> filtered = rootScoped.Where(item =>
        {
            if (!string.Equals(ActiveCategoryFilter, "ALL", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(item.Category.ToString(), ActiveCategoryFilter, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!string.IsNullOrEmpty(q))
            {
                string hay = $"{item.ProjectName} {item.RelPath} {item.FullPath}".ToLowerInvariant();
                if (!hay.Contains(q))
                {
                    return false;
                }
            }

            return true;
        });

        List<CacheItem> sorted = SortMode switch
        {
            SortMode.ModifiedDesc => filtered.OrderByDescending(i => i.ModifiedEpochMs).ToList(),
            SortMode.PathAsc => filtered.OrderBy(i => i.RelPath, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => filtered.OrderByDescending(i => i.SizeBytes).ThenBy(i => i.RelPath, StringComparer.OrdinalIgnoreCase).ToList()
        };

        long maxBytes = Math.Max(1L, sorted.Count > 0 ? sorted.Max(i => i.SizeBytes) : 1L);
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        VisibleRows.Clear();
        foreach (CacheItem item in sorted)
        {
            string badgeHex = item.Category switch
            {
                CacheCategory.RustTauri => "#d29922",
                CacheCategory.DotNet => "#bc8cff",
                CacheCategory.DotNetArtifacts => "#58a6ff",
                CacheCategory.JsCache => "#e3b341",
                CacheCategory.PythonCache => "#3fb950",
                CacheCategory.NodeModules => "#f85149",
                _ => "#8b949e"
            };

            VisibleRows.Add(new ScanResultRowItem
            {
                Id = item.Id,
                Root = item.Root,
                RelPath = item.RelPath,
                FullPath = item.FullPath,
                ProjectName = item.ProjectName,
                CategoryLabel = FormatHelper.CategoryLabel(item.Category),
                CategoryBadgeHex = badgeHex,
                SizeBytes = item.SizeBytes,
                FormattedSize = FormatHelper.FormatBytes(item.SizeBytes),
                FileCount = item.FileCount,
                FormattedFiles = FormatHelper.FormatCount(item.FileCount),
                ModifiedEpochMs = item.ModifiedEpochMs,
                ModifiedRelative = FormatHelper.FormatRelativeTime(item.ModifiedEpochMs, nowMs),
                BarWidthRatio = Math.Clamp((double)item.SizeBytes / maxBytes, 0.04, 1.0),
                IsSelected = _selectedIds.Contains(item.Id)
            });
        }

        UpdateSelectionSummaryOnly();
        RefreshStatusBanner();
    }

    private void UpdateSelectionSummaryOnly()
    {
        string activeRootKey = PathNormalizer.NormalizeKey(ActiveRootFilter);
        List<CacheItem> rootScoped = string.Equals(ActiveRootFilter, "ALL", StringComparison.OrdinalIgnoreCase)
            ? _allItems
            : _allItems.Where(i =>
                string.Equals(PathNormalizer.NormalizeKey(i.Root), activeRootKey, StringComparison.Ordinal)).ToList();

        List<CacheItem> selected = rootScoped.Where(i => _selectedIds.Contains(i.Id)).ToList();
        long selBytes = selected.Sum(i => i.SizeBytes);

        SelectedSpaceText = FormatHelper.FormatBytes(selBytes);
        SelectedCountSubText = $"{selected.Count} of {rootScoped.Count} selected";
    }

    private void RefreshStatusBanner()
    {
        if (IsScanning || IsDeleting)
        {
            return;
        }

        string activeRootKey = PathNormalizer.NormalizeKey(ActiveRootFilter);
        List<CacheItem> rootScoped = string.Equals(ActiveRootFilter, "ALL", StringComparison.OrdinalIgnoreCase)
            ? _allItems
            : _allItems.Where(i =>
                string.Equals(PathNormalizer.NormalizeKey(i.Root), activeRootKey, StringComparison.Ordinal)).ToList();

        if (rootScoped.Count > 0)
        {
            long bytes = rootScoped.Sum(i => i.SizeBytes);
            StatusBannerText = $"Ready ({rootScoped.Count} targets, {FormatHelper.FormatBytes(bytes)})";
        }
        else
        {
            StatusBannerText = "Ready";
        }
    }

    private List<CacheItem> GetSelectedItems()
    {
        bool allRoots = string.Equals(ActiveRootFilter, "ALL", StringComparison.OrdinalIgnoreCase);
        string activeRootKey = PathNormalizer.NormalizeKey(ActiveRootFilter);

        return _allItems
            .Where(item =>
                _selectedIds.Contains(item.Id) &&
                (allRoots ||
                 string.Equals(
                     PathNormalizer.NormalizeKey(item.Root),
                     activeRootKey,
                     StringComparison.Ordinal)))
            .ToList();
    }

    private void PersistSettings()
    {
        _storage.SaveSettings(new PortableSettings
        {
            Workspaces = Roots.ToList(),
            IncludeNodeModules = IncludeNodeModules,
            UseRecycleBin = UseRecycleBin,
            SortMode = SortMode,
            AutoCheckUpdate = AutoCheckUpdate
        });
    }
}
