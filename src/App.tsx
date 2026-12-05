import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { invoke } from "@tauri-apps/api/core";
import { listen } from "@tauri-apps/api/event";
import { open as openDialog } from "@tauri-apps/plugin-dialog";
import {
  FolderPlus,
  RefreshCw,
  Trash2,
  FolderOpen,
  Copy,
  Search,
  Check,
  X,
  HardDrive,
  Clock,
  FileStack,
  Layers,
  Sparkles,
  CheckSquare,
  Square,
  ArrowUpDown,
  Loader2,
} from "lucide-react";
import { Locale, TranslationKey, t } from "./i18n/translations";
import {
  AppMeta,
  AppUpdateInfo,
  AppUpdateProgress,
  CATEGORY_ORDER,
  CATEGORY_STYLE,
  CacheCategory,
  CacheItem,
  DeleteProgress,
  DeleteReport,
  ScanProgress,
  ScanReport,
  SortKey,
  ToastItem,
} from "./types";
import {
  formatBytes,
  formatDuration,
  formatNumber,
  formatRelativeTime,
} from "./utils/format";
import { TitleBar } from "./components/TitleBar";
import { ToastContainer } from "./components/ToastContainer";
import { ConfirmCleanModal } from "./components/ConfirmCleanModal";
import { AboutModal } from "./components/AboutModal";

const STORAGE_ROOTS_KEY = "build-cleaner.workspaces.v1";
const STORAGE_THEME_KEY = "build-cleaner.theme.v1";
const STORAGE_LANG_KEY = "build-cleaner.lang.v1";

export function App() {
  const [theme, setTheme] = useState<"light" | "dark">(() => {
    const saved = localStorage.getItem(STORAGE_THEME_KEY);
    return saved === "dark" ? "dark" : "light";
  });

  const [locale, setLocale] = useState<Locale>(() => {
    const saved = localStorage.getItem(STORAGE_LANG_KEY);
    if (saved === "en" || saved === "id" || saved === "ja" || saved === "zh") {
      return saved;
    }
    return "en";
  });

  const [roots, setRoots] = useState<string[]>(() => {
    try {
      const raw = localStorage.getItem(STORAGE_ROOTS_KEY);
      if (raw) {
        const parsed = JSON.parse(raw);
        if (Array.isArray(parsed) && parsed.length > 0) return parsed;
      }
    } catch {
      // ignore
    }
    return [];
  });

  const [activeRootFilter, setActiveRootFilter] = useState<string | "ALL">("ALL");
  const [activeCategory, setActiveCategory] = useState<CacheCategory | "ALL">("ALL");
  const [includeNodeModules, setIncludeNodeModules] = useState(false);

  const [items, setItems] = useState<CacheItem[]>([]);
  const [scanDurationMs, setScanDurationMs] = useState<number>(0);
  const [isScanning, setIsScanning] = useState(false);
  const [scanProgress, setScanProgress] = useState<ScanProgress | null>(null);

  const [selectedIds, setSelectedIds] = useState<Set<string>>(new Set());
  const [searchQuery, setSearchQuery] = useState("");
  const [sortKey, setSortKey] = useState<SortKey>("size_desc");

  const [confirmOpen, setConfirmOpen] = useState(false);
  const [useRecycleBin, setUseRecycleBin] = useState(true);
  const [isDeleting, setIsDeleting] = useState(false);
  const [deleteProgress, setDeleteProgress] = useState<DeleteProgress | null>(null);

  const [aboutOpen, setAboutOpen] = useState(false);
  const [appMeta, setAppMeta] = useState<AppMeta | null>(null);
  const [updateInfo, setUpdateInfo] = useState<AppUpdateInfo | null>(null);
  const [isCheckingUpdate, setIsCheckingUpdate] = useState(false);
  const [isInstallingUpdate, setIsInstallingUpdate] = useState(false);
  const [updateProgress, setUpdateProgress] = useState<AppUpdateProgress | null>(null);

  const [toasts, setToasts] = useState<ToastItem[]>([]);
  const initializedRef = useRef(false);
  const localeRef = useRef<Locale>(locale);
  localeRef.current = locale;

  // Sync theme
  useEffect(() => {
    document.documentElement.setAttribute("data-theme", theme);
    localStorage.setItem(STORAGE_THEME_KEY, theme);
  }, [theme]);

  // Persist language
  useEffect(() => {
    document.documentElement.setAttribute("lang", locale);
    localStorage.setItem(STORAGE_LANG_KEY, locale);
  }, [locale]);

  // Persist workspaces
  useEffect(() => {
    localStorage.setItem(STORAGE_ROOTS_KEY, JSON.stringify(roots));
  }, [roots]);

  const pushToast = useCallback(
    (
      variant: ToastItem["variant"],
      title: string,
      description?: string,
      options?: { durationMs?: number; actionLabel?: string; onAction?: () => void }
    ) => {
      const id = `${Date.now()}-${Math.random().toString(36).slice(2, 7)}`;
      const durationMs = options?.durationMs ?? 4200;
      const toast: ToastItem = {
        id,
        variant,
        title,
        description,
        durationMs,
        actionLabel: options?.actionLabel,
        onAction: options?.onAction,
      };
      setToasts((prev) => [...prev.slice(-3), toast]);
      window.setTimeout(() => {
        setToasts((prev) => prev.filter((tItem) => tItem.id !== id));
      }, durationMs);
    },
    []
  );

  const dismissToast = useCallback((id: string) => {
    setToasts((prev) => prev.filter((tItem) => tItem.id !== id));
  }, []);

  const runScan = useCallback(
    async (targetRoots: string[], includeNm: boolean, silentToast = false) => {
      const lang = localeRef.current;
      if (targetRoots.length === 0) {
        setItems([]);
        setSelectedIds(new Set());
        setScanDurationMs(0);
        return;
      }

      setIsScanning(true);
      setScanProgress({
        scanned_dirs: 0,
        found_count: 0,
        current_path: targetRoots[0],
      });

      try {
        const report = await invoke<ScanReport>("scan_directories", {
          roots: targetRoots,
          includeNodeModules: includeNm,
        });
        setItems(report.items);
        setScanDurationMs(report.duration_ms);
        const autoSelect = new Set<string>();
        for (const item of report.items) {
          if (item.category !== "node_modules") {
            autoSelect.add(item.id);
          }
        }
        setSelectedIds(autoSelect);

        if (!silentToast) {
          if (report.items.length === 0) {
            pushToast(
              "info",
              t(lang, "toast.scan_clean.title"),
              t(lang, "toast.scan_clean.desc", {
                duration: formatDuration(report.duration_ms, lang),
              })
            );
          } else {
            pushToast(
              "success",
              t(lang, "toast.scan_found.title", { count: report.items.length }),
              t(lang, "toast.scan_found.desc", {
                size: formatBytes(report.total_bytes),
                duration: formatDuration(report.duration_ms, lang),
              })
            );
          }
        }
      } catch (err) {
        pushToast("error", t(lang, "toast.scan_error.title"), String(err));
      } finally {
        setIsScanning(false);
        setScanProgress(null);
      }
    },
    [pushToast]
  );

  const handleCheckUpdate = useCallback(
    async (silent = false) => {
      const lang = localeRef.current;
      setIsCheckingUpdate(true);
      try {
        const info = await invoke<AppUpdateInfo>("check_app_update");
        setUpdateInfo(info);

        if (info.update_available && info.latest_version) {
          pushToast(
            "info",
            t(lang, "toast.update_found.title", { version: info.latest_version }),
            t(lang, "toast.update_found.desc"),
            {
              durationMs: 7000,
              actionLabel: t(lang, "toast.update_found.action"),
              onAction: () => setAboutOpen(true),
            }
          );
        } else if (!silent) {
          if (info.status === "up_to_date") {
            pushToast(
              "success",
              t(lang, "toast.update_up_to_date.title"),
              t(lang, "toast.update_up_to_date.desc", {
                version: info.current_version,
              })
            );
          } else if (info.status === "no_releases") {
            pushToast(
              "info",
              t(lang, "toast.update_no_releases.title"),
              t(lang, "toast.update_no_releases.desc")
            );
          } else {
            pushToast("error", t(lang, "toast.update_error"), info.message);
          }
        }
      } catch (err) {
        if (!silent) {
          pushToast("error", t(lang, "toast.update_error"), String(err));
        }
      } finally {
        setIsCheckingUpdate(false);
      }
    },
    [pushToast]
  );

  // Reveal frameless window, load metadata, bootstrap default workspace & silent update check
  useEffect(() => {
    invoke("show_main_window").catch(() => {});
    invoke<AppMeta>("get_app_meta")
      .then(setAppMeta)
      .catch(() => {});

    const updateTimer = window.setTimeout(() => {
      handleCheckUpdate(true);
    }, 3000);

    if (!initializedRef.current) {
      initializedRef.current = true;

      const savedRaw = localStorage.getItem(STORAGE_ROOTS_KEY);
      let initialRoots: string[] = [];
      if (savedRaw) {
        try {
          const parsed = JSON.parse(savedRaw);
          if (Array.isArray(parsed)) initialRoots = parsed;
        } catch {
          // ignore
        }
      }

      if (initialRoots.length > 0) {
        setRoots(initialRoots);
        runScan(initialRoots, false, true);
      }
    }

    return () => {
      window.clearTimeout(updateTimer);
    };
  }, [runScan, handleCheckUpdate]);

  // Listen to scan, delete & app-update progress events from Rust
  useEffect(() => {
    let unlistenScan: (() => void) | undefined;
    let unlistenDelete: (() => void) | undefined;
    let unlistenUpdate: (() => void) | undefined;

    listen<ScanProgress>("scan-progress", (ev) => {
      setScanProgress(ev.payload);
    })
      .then((fn) => {
        unlistenScan = fn;
      })
      .catch(() => {});

    listen<DeleteProgress>("delete-progress", (ev) => {
      setDeleteProgress(ev.payload);
    })
      .then((fn) => {
        unlistenDelete = fn;
      })
      .catch(() => {});

    listen<AppUpdateProgress>("app-update-progress", (ev) => {
      setUpdateProgress(ev.payload);
    })
      .then((fn) => {
        unlistenUpdate = fn;
      })
      .catch(() => {});

    return () => {
      if (unlistenScan) unlistenScan();
      if (unlistenDelete) unlistenDelete();
      if (unlistenUpdate) unlistenUpdate();
    };
  }, []);

  const handleInstallUpdate = async () => {
    if (!updateInfo?.asset_url || !updateInfo?.asset_name) return;
    setIsInstallingUpdate(true);
    setUpdateProgress({
      phase: "downloading",
      downloaded_bytes: 0,
      total_bytes: updateInfo.asset_size ?? null,
      percent: 0,
      speed_bps: 0,
      message: t(locale, "about.update.phase.downloading"),
    });

    try {
      await invoke("install_app_update", {
        assetUrl: updateInfo.asset_url,
        assetName: updateInfo.asset_name,
      });
    } catch (err) {
      pushToast("error", t(locale, "toast.update_install_error"), String(err), {
        durationMs: 6500,
      });
      setIsInstallingUpdate(false);
      setUpdateProgress(null);
    }
  };

  const handleOpenUrl = async (url: string) => {
    try {
      await invoke("open_external_url", { url });
    } catch (err) {
      pushToast("error", t(locale, "toast.open_url_error"), String(err));
    }
  };

  const handleAddWorkspace = async () => {
    try {
      const selected = await openDialog({
        directory: true,
        multiple: false,
        title: t(locale, "toast.dialog.select_title"),
      });
      if (!selected || Array.isArray(selected)) return;

      const normalized = selected.trim();
      const exists = roots.some(
        (r) => r.toLowerCase() === normalized.toLowerCase()
      );
      if (exists) {
        pushToast("info", t(locale, "toast.workspace_exists"), normalized);
        return;
      }

      const nextRoots = [...roots, normalized];
      setRoots(nextRoots);
      setActiveRootFilter("ALL");
      pushToast("success", t(locale, "toast.workspace_added"), normalized);
      await runScan(nextRoots, includeNodeModules, true);
    } catch (err) {
      pushToast("error", t(locale, "toast.workspace_pick_error"), String(err));
    }
  };

  const handleRemoveWorkspace = (targetRoot: string) => {
    const nextRoots = roots.filter((r) => r !== targetRoot);
    setRoots(nextRoots);
    if (activeRootFilter === targetRoot) {
      setActiveRootFilter("ALL");
    }
    setItems((prev) => prev.filter((item) => item.root !== targetRoot));
    setSelectedIds((prev) => {
      const next = new Set(prev);
      for (const item of items) {
        if (item.root === targetRoot) next.delete(item.id);
      }
      return next;
    });

    pushToast("info", t(locale, "toast.workspace_removed"), targetRoot, {
      durationMs: 5500,
      actionLabel: t(locale, "toast.undo"),
      onAction: () => {
        setRoots((curr) => {
          if (curr.includes(targetRoot)) return curr;
          const restored = [...curr, targetRoot];
          runScan(restored, includeNodeModules, true);
          return restored;
        });
      },
    });
  };

  const handleToggleIncludeNodeModules = () => {
    const nextVal = !includeNodeModules;
    setIncludeNodeModules(nextVal);
    if (roots.length > 0) {
      const targetRoots = activeRootFilter === "ALL" ? roots : [activeRootFilter];
      runScan(targetRoots, nextVal, true);
    }
  };

  const handleScanNow = () => {
    const targetRoots = activeRootFilter === "ALL" ? roots : [activeRootFilter];
    runScan(targetRoots, includeNodeModules, false);
  };

  const rootScopedItems = useMemo(() => {
    if (activeRootFilter === "ALL") return items;
    return items.filter((item) => item.root === activeRootFilter);
  }, [items, activeRootFilter]);

  const categoryStats = useMemo(() => {
    const map = new Map<CacheCategory, { count: number; bytes: number }>();
    for (const cat of CATEGORY_ORDER) {
      map.set(cat, { count: 0, bytes: 0 });
    }
    for (const item of rootScopedItems) {
      const entry = map.get(item.category);
      if (entry) {
        entry.count += 1;
        entry.bytes += item.size_bytes;
      }
    }
    return map;
  }, [rootScopedItems]);

  const visibleItems = useMemo(() => {
    const q = searchQuery.trim().toLowerCase();
    const filtered = rootScopedItems.filter((item) => {
      if (activeCategory !== "ALL" && item.category !== activeCategory) {
        return false;
      }
      if (q) {
        const hay = `${item.project_name} ${item.rel_path} ${item.full_path}`.toLowerCase();
        if (!hay.includes(q)) return false;
      }
      return true;
    });

    const sorted = [...filtered];
    sorted.sort((a, b) => {
      if (sortKey === "size_desc") return b.size_bytes - a.size_bytes;
      if (sortKey === "modified_desc") return b.modified_epoch_ms - a.modified_epoch_ms;
      return a.rel_path.localeCompare(b.rel_path);
    });
    return sorted;
  }, [rootScopedItems, activeCategory, searchQuery, sortKey]);

  const totalBytes = useMemo(
    () => rootScopedItems.reduce((acc, i) => acc + i.size_bytes, 0),
    [rootScopedItems]
  );

  const totalFiles = useMemo(
    () => rootScopedItems.reduce((acc, i) => acc + i.file_count, 0),
    [rootScopedItems]
  );

  const selectedItems = useMemo(
    () => rootScopedItems.filter((i) => selectedIds.has(i.id)),
    [rootScopedItems, selectedIds]
  );

  const selectedBytes = useMemo(
    () => selectedItems.reduce((acc, i) => acc + i.size_bytes, 0),
    [selectedItems]
  );

  const maxVisibleBytes = useMemo(
    () => visibleItems.reduce((m, i) => Math.max(m, i.size_bytes), 1),
    [visibleItems]
  );

  const allVisibleSelected =
    visibleItems.length > 0 && visibleItems.every((i) => selectedIds.has(i.id));

  const toggleItem = (id: string) => {
    setSelectedIds((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  };

  const toggleSelectAllVisible = () => {
    setSelectedIds((prev) => {
      const next = new Set(prev);
      if (allVisibleSelected) {
        for (const item of visibleItems) next.delete(item.id);
      } else {
        for (const item of visibleItems) next.add(item.id);
      }
      return next;
    });
  };

  const handleCopyPath = async (path: string) => {
    try {
      await navigator.clipboard.writeText(path);
      pushToast("info", t(locale, "toast.copied.title"), path, { durationMs: 2600 });
    } catch {
      pushToast("error", t(locale, "toast.copied.error"));
    }
  };

  const handleOpenExplorer = async (path: string) => {
    try {
      await invoke("open_in_explorer", { path });
    } catch (err) {
      pushToast("error", t(locale, "toast.explorer_error"), String(err));
    }
  };

  const handleConfirmDelete = async () => {
    if (selectedItems.length === 0) return;

    setIsDeleting(true);
    setDeleteProgress({
      completed: 0,
      total: selectedItems.length,
      current_path: selectedItems[0].full_path,
      freed_bytes: 0,
    });

    try {
      const targets = selectedItems.map((i) => ({
        full_path: i.full_path,
        size_bytes: i.size_bytes,
      }));
      const report = await invoke<DeleteReport>("delete_cache_items", {
        targets,
        useRecycleBin,
      });

      const failedSet = new Set(report.failed.map((f) => f.full_path.toLowerCase()));
      const removedIds = new Set(
        selectedItems
          .filter((i) => !failedSet.has(i.full_path.toLowerCase()))
          .map((i) => i.id)
      );

      setItems((prev) => prev.filter((i) => !removedIds.has(i.id)));
      setSelectedIds((prev) => {
        const next = new Set(prev);
        for (const id of removedIds) next.delete(id);
        return next;
      });
      setConfirmOpen(false);

      if (report.failed.length === 0) {
        const modeLabel = report.used_recycle_bin
          ? t(locale, "confirm.recycle.title")
          : t(locale, "confirm.permanent.title");
        pushToast(
          "success",
          t(locale, "toast.clean_done.title", { count: report.deleted_count }),
          t(locale, "toast.clean_done.desc", {
            size: formatBytes(report.freed_bytes),
            mode: modeLabel,
            duration: formatDuration(report.duration_ms, locale),
          }),
          { durationMs: 5500 }
        );
      } else {
        pushToast(
          "warning",
          t(locale, "toast.clean_partial.title", {
            ok: report.deleted_count,
            fail: report.failed.length,
          }),
          t(locale, "toast.clean_partial.desc", { reason: report.failed[0].reason }),
          { durationMs: 6500 }
        );
      }
    } catch (err) {
      pushToast("error", t(locale, "toast.clean_error"), String(err));
    } finally {
      setIsDeleting(false);
      setDeleteProgress(null);
    }
  };

  const statusText = isDeleting
    ? t(locale, "title.status.cleaning", {
        done: deleteProgress?.completed ?? 0,
        total: deleteProgress?.total ?? 0,
      })
    : isScanning
    ? t(locale, "title.status.scanning", {
        dirs: scanProgress?.scanned_dirs ?? 0,
        found: scanProgress?.found_count ?? 0,
      })
    : rootScopedItems.length > 0
    ? t(locale, "title.status.ready_items", {
        count: rootScopedItems.length,
        size: formatBytes(totalBytes),
      })
    : t(locale, "title.status.ready");

  return (
    <div
      className="h-screen w-screen flex flex-col overflow-hidden"
      style={{ backgroundColor: "var(--bg-canvas)" }}
    >
      <TitleBar
        theme={theme}
        onToggleTheme={() => setTheme((prev) => (prev === "light" ? "dark" : "light"))}
        locale={locale}
        onChangeLocale={setLocale}
        isScanning={isScanning}
        isDeleting={isDeleting}
        statusText={statusText}
        updateAvailable={Boolean(updateInfo?.update_available)}
        onOpenAbout={() => setAboutOpen(true)}
      />

      <div className="flex-1 flex min-h-0 overflow-hidden">
        {/* Left Sidebar */}
        <aside
          className="w-[292px] shrink-0 border-r flex flex-col min-h-0"
          style={{
            backgroundColor: "var(--bg-surface)",
            borderColor: "var(--border-hairline)",
          }}
        >
          {/* Workspace Header & Actions */}
          <div
            className="p-3.5 border-b space-y-2.5"
            style={{ borderColor: "var(--border-hairline)" }}
          >
            <div className="flex items-center justify-between">
              <span
                className="text-[11px] font-semibold uppercase tracking-wider"
                style={{ color: "var(--ink-muted)" }}
              >
                {t(locale, "sidebar.workspaces", { count: roots.length })}
              </span>
              <button
                type="button"
                onClick={handleScanNow}
                disabled={isScanning || roots.length === 0}
                className="btn-base btn-ghost h-6 px-2 text-[11px]"
                title={t(locale, "sidebar.scan_tooltip")}
              >
                <RefreshCw size={12} className={isScanning ? "animate-spin" : ""} />
                {t(locale, "sidebar.scan")}
              </button>
            </div>

            <div className="grid grid-cols-2 gap-2">
              <button
                type="button"
                onClick={handleAddWorkspace}
                disabled={isScanning}
                className="btn-base btn-primary h-8 px-2.5 text-[11px]"
              >
                <FolderPlus size={13} />
                {t(locale, "sidebar.add_folder")}
              </button>

              <button
                type="button"
                onClick={() => {
                  setActiveRootFilter("ALL");
                  runScan(roots, includeNodeModules, false);
                }}
                disabled={isScanning || roots.length === 0}
                className="btn-base btn-secondary h-8 px-2.5 text-[11px]"
              >
                <Sparkles size={13} style={{ color: "var(--zed-cobalt)" }} />
                {t(locale, "sidebar.scan_all")}
              </button>
            </div>
          </div>

          {/* Workspace List */}
          <div className="flex-1 overflow-y-auto p-3 space-y-4">
            <div className="space-y-1">
              {roots.length > 1 && (
                <button
                  type="button"
                  onClick={() => setActiveRootFilter("ALL")}
                  className="w-full text-left px-2.5 py-2 rounded-lg border text-[11px] flex items-center justify-between transition-colors cursor-pointer"
                  style={{
                    backgroundColor:
                      activeRootFilter === "ALL" ? "var(--bg-selected)" : "transparent",
                    borderColor:
                      activeRootFilter === "ALL"
                        ? "var(--zed-cobalt)"
                        : "transparent",
                    color:
                      activeRootFilter === "ALL"
                        ? "var(--zed-cobalt)"
                        : "var(--ink-secondary)",
                  }}
                >
                  <span className="font-semibold">{t(locale, "sidebar.all_workspaces")}</span>
                  <span className="text-[10px]">{items.length}</span>
                </button>
              )}

              {roots.length === 0 ? (
                <div
                  className="rounded-lg border border-dashed p-3 text-center text-[11px]"
                  style={{
                    borderColor: "var(--border-strong)",
                    color: "var(--ink-muted)",
                  }}
                >
                  {t(locale, "sidebar.empty_workspaces")}
                </div>
              ) : (
                roots.map((root) => {
                  const active = activeRootFilter === root;
                  const count = items.filter((i) => i.root === root).length;
                  const folderName =
                    root.split(/[\\/]/).filter(Boolean).pop() ?? root;

                  return (
                    <div
                      key={root}
                      className="group flex items-center gap-1.5 rounded-lg border px-2.5 py-2 transition-colors"
                      style={{
                        backgroundColor: active
                          ? "var(--bg-selected)"
                          : "var(--bg-subtle)",
                        borderColor: active
                          ? "var(--zed-cobalt)"
                          : "var(--border-hairline)",
                      }}
                    >
                      <button
                        type="button"
                        onClick={() =>
                          setActiveRootFilter((curr) =>
                            curr === root && roots.length > 1 ? "ALL" : root
                          )
                        }
                        className="flex-1 min-w-0 text-left cursor-pointer"
                        title={root}
                      >
                        <div className="flex items-center justify-between gap-2">
                          <span
                            className="text-[12px] font-medium truncate"
                            style={{
                              color: active
                                ? "var(--zed-cobalt)"
                                : "var(--ink-primary)",
                            }}
                          >
                            {folderName}
                          </span>
                          <span
                            className="text-[10px] px-1.5 py-0.5 rounded shrink-0"
                            style={{
                              backgroundColor: "var(--bg-surface)",
                              color: "var(--ink-muted)",
                            }}
                          >
                            {count}
                          </span>
                        </div>
                        <div
                          className="text-[10px] truncate mt-0.5"
                          style={{ color: "var(--ink-muted)" }}
                        >
                          {root}
                        </div>
                      </button>

                      <button
                        type="button"
                        onClick={() => handleRemoveWorkspace(root)}
                        aria-label={`${t(locale, "sidebar.remove_workspace")} ${root}`}
                        title={t(locale, "sidebar.remove_workspace")}
                        className="w-6 h-6 rounded flex items-center justify-center shrink-0 opacity-60 group-hover:opacity-100 hover:bg-[var(--danger-soft)] hover:text-[var(--danger)] cursor-pointer transition-all"
                        style={{ color: "var(--ink-muted)" }}
                      >
                        <X size={12} />
                      </button>
                    </div>
                  );
                })
              )}
            </div>

            {/* Scan Options */}
            <div
              className="pt-3 border-t space-y-2"
              style={{ borderColor: "var(--border-hairline)" }}
            >
              <span
                className="text-[11px] font-semibold uppercase tracking-wider block"
                style={{ color: "var(--ink-muted)" }}
              >
                {t(locale, "sidebar.scan_options")}
              </span>

              <button
                type="button"
                onClick={handleToggleIncludeNodeModules}
                disabled={isScanning}
                className="w-full text-left p-2.5 rounded-lg border transition-all cursor-pointer disabled:opacity-60"
                style={{
                  backgroundColor: includeNodeModules
                    ? "var(--warning-soft)"
                    : "var(--bg-subtle)",
                  borderColor: includeNodeModules
                    ? "rgba(217, 119, 6, 0.35)"
                    : "var(--border-hairline)",
                }}
              >
                <div className="flex items-center justify-between gap-2">
                  <span
                    className="text-[11px] font-medium"
                    style={{ color: "var(--ink-primary)" }}
                  >
                    {t(locale, "sidebar.include_nm")}
                  </span>
                  <span
                    className="w-8 h-4.5 rounded-full p-0.5 transition-colors flex items-center"
                    style={{
                      backgroundColor: includeNodeModules
                        ? "var(--warning)"
                        : "var(--border-strong)",
                      justifyContent: includeNodeModules
                        ? "flex-end"
                        : "flex-start",
                    }}
                  >
                    <span className="w-3.5 h-3.5 rounded-full bg-white shadow-sm" />
                  </span>
                </div>
                <p
                  className="text-[10px] mt-1 leading-relaxed"
                  style={{ color: "var(--ink-muted)" }}
                >
                  {includeNodeModules
                    ? t(locale, "sidebar.include_nm_on")
                    : t(locale, "sidebar.include_nm_off")}
                </p>
              </button>
            </div>

            {/* Category Filters */}
            <div
              className="pt-3 border-t space-y-1.5"
              style={{ borderColor: "var(--border-hairline)" }}
            >
              <span
                className="text-[11px] font-semibold uppercase tracking-wider block mb-2"
                style={{ color: "var(--ink-muted)" }}
              >
                {t(locale, "sidebar.categories")}
              </span>

              <button
                type="button"
                onClick={() => setActiveCategory("ALL")}
                className="w-full px-2.5 py-1.5 rounded-lg border text-[11px] flex items-center justify-between cursor-pointer transition-colors"
                style={{
                  backgroundColor:
                    activeCategory === "ALL" ? "var(--bg-selected)" : "transparent",
                  borderColor:
                    activeCategory === "ALL"
                      ? "var(--zed-cobalt)"
                      : "transparent",
                  color:
                    activeCategory === "ALL"
                      ? "var(--zed-cobalt)"
                      : "var(--ink-primary)",
                }}
              >
                <span className="font-medium">{t(locale, "sidebar.all_categories")}</span>
                <span className="text-[10px] font-semibold">
                  {formatBytes(totalBytes)}
                </span>
              </button>

              {CATEGORY_ORDER.map((cat) => {
                const style = CATEGORY_STYLE[cat];
                const stat = categoryStats.get(cat) ?? { count: 0, bytes: 0 };
                if (cat === "node_modules" && !includeNodeModules && stat.count === 0) {
                  return null;
                }
                const active = activeCategory === cat;

                return (
                  <button
                    key={cat}
                    type="button"
                    onClick={() =>
                      setActiveCategory((curr) => (curr === cat ? "ALL" : cat))
                    }
                    className="w-full px-2.5 py-1.5 rounded-lg border text-[11px] flex items-center justify-between gap-2 cursor-pointer transition-colors"
                    style={{
                      backgroundColor: active ? "var(--bg-selected)" : "transparent",
                      borderColor: active ? "var(--zed-cobalt)" : "transparent",
                      opacity: stat.count === 0 ? 0.52 : 1,
                    }}
                  >
                    <span className="flex items-center gap-2 min-w-0">
                      <span
                        className="w-2 h-2 rounded-full shrink-0"
                        style={{ backgroundColor: style.color }}
                      />
                      <span
                        className="truncate"
                        style={{
                          color: active
                            ? "var(--zed-cobalt)"
                            : "var(--ink-secondary)",
                        }}
                      >
                        {t(locale, `cat.${cat}.label` as TranslationKey)}
                      </span>
                    </span>
                    <span
                      className="text-[10px] shrink-0"
                      style={{ color: "var(--ink-muted)" }}
                    >
                      {stat.count > 0 ? formatBytes(stat.bytes) : "0"}
                    </span>
                  </button>
                );
              })}
            </div>
          </div>
        </aside>

        {/* Main Content */}
        <main className="flex-1 flex flex-col min-w-0 min-h-0 overflow-hidden">
          {/* 4-Column Zed-Style Architectural Metric Strip */}
          <section
            className="grid grid-cols-2 lg:grid-cols-4 border-b shrink-0"
            style={{
              backgroundColor: "var(--bg-surface)",
              borderColor: "var(--border-hairline)",
            }}
          >
            <div
              className="p-4 border-r border-b lg:border-b-0"
              style={{ borderColor: "var(--border-hairline)" }}
            >
              <div
                className="flex items-center gap-1.5 text-[10px] uppercase tracking-wider"
                style={{ color: "var(--ink-muted)" }}
              >
                <HardDrive size={12} style={{ color: "var(--zed-cobalt)" }} />
                {t(locale, "metric.reclaimable")}
              </div>
              <div
                className="text-[22px] font-bold tracking-tight mt-1"
                style={{ color: "var(--zed-cobalt)" }}
              >
                {formatBytes(totalBytes)}
              </div>
              <div className="text-[11px] mt-0.5" style={{ color: "var(--ink-muted)" }}>
                {t(locale, "metric.reclaimable_sub", { count: rootScopedItems.length })}
              </div>
            </div>

            <div
              className="p-4 lg:border-r border-b lg:border-b-0"
              style={{ borderColor: "var(--border-hairline)" }}
            >
              <div
                className="flex items-center gap-1.5 text-[10px] uppercase tracking-wider"
                style={{ color: "var(--ink-muted)" }}
              >
                <Layers size={12} />
                {t(locale, "metric.selected")}
              </div>
              <div
                className="text-[22px] font-bold tracking-tight mt-1"
                style={{ color: "var(--ink-primary)" }}
              >
                {formatBytes(selectedBytes)}
              </div>
              <div className="text-[11px] mt-0.5" style={{ color: "var(--ink-muted)" }}>
                {t(locale, "metric.selected_sub", {
                  selected: selectedItems.length,
                  total: rootScopedItems.length,
                })}
              </div>
            </div>

            <div
              className="p-4 border-r"
              style={{ borderColor: "var(--border-hairline)" }}
            >
              <div
                className="flex items-center gap-1.5 text-[10px] uppercase tracking-wider"
                style={{ color: "var(--ink-muted)" }}
              >
                <FileStack size={12} />
                {t(locale, "metric.total_files")}
              </div>
              <div
                className="text-[22px] font-bold tracking-tight mt-1"
                style={{ color: "var(--ink-primary)" }}
              >
                {formatNumber(totalFiles, locale)}
              </div>
              <div className="text-[11px] mt-0.5" style={{ color: "var(--ink-muted)" }}>
                {t(locale, "metric.total_files_sub")}
              </div>
            </div>

            <div className="p-4">
              <div
                className="flex items-center gap-1.5 text-[10px] uppercase tracking-wider"
                style={{ color: "var(--ink-muted)" }}
              >
                <Clock size={12} />
                {t(locale, "metric.scan_time")}
              </div>
              <div
                className="text-[22px] font-bold tracking-tight mt-1"
                style={{ color: "var(--ink-primary)" }}
              >
                {isScanning ? "..." : formatDuration(scanDurationMs, locale)}
              </div>
              <div className="text-[11px] mt-0.5 truncate" style={{ color: "var(--ink-muted)" }}>
                {isScanning
                  ? t(locale, "metric.scan_time_scanning", {
                      dirs: scanProgress?.scanned_dirs ?? 0,
                    })
                  : t(locale, "metric.scan_time_sub")}
              </div>
            </div>
          </section>

          {/* Segmented Proportional Bar */}
          {totalBytes > 0 && (
            <div
              className="px-4 py-2.5 border-b shrink-0 flex flex-col gap-1.5"
              style={{
                backgroundColor: "var(--bg-canvas)",
                borderColor: "var(--border-hairline)",
              }}
            >
              <div
                className="h-2 w-full rounded-full overflow-hidden flex gap-0.5"
                style={{ backgroundColor: "var(--bg-subtle)" }}
              >
                {CATEGORY_ORDER.map((cat) => {
                  const stat = categoryStats.get(cat);
                  if (!stat || stat.bytes === 0) return null;
                  const widthPct = Math.max(1.2, (stat.bytes / totalBytes) * 100);
                  const style = CATEGORY_STYLE[cat];
                  const label = t(locale, `cat.${cat}.label` as TranslationKey);
                  return (
                    <button
                      key={cat}
                      type="button"
                      onClick={() =>
                        setActiveCategory((curr) => (curr === cat ? "ALL" : cat))
                      }
                      title={`${label}: ${formatBytes(stat.bytes)} (${stat.count})`}
                      className="h-full transition-all duration-300 cursor-pointer hover:opacity-85"
                      style={{
                        width: `${widthPct}%`,
                        backgroundColor: style.color,
                      }}
                    />
                  );
                })}
              </div>
            </div>
          )}

          {/* Toolbar */}
          <div
            className="px-4 py-3 border-b shrink-0 flex flex-wrap items-center justify-between gap-2.5"
            style={{
              backgroundColor: "var(--bg-surface)",
              borderColor: "var(--border-hairline)",
            }}
          >
            <div className="flex items-center gap-2 flex-1 min-w-[220px]">
              <div
                className="flex items-center gap-2 px-2.5 h-8 rounded-lg border flex-1 max-w-[340px]"
                style={{
                  backgroundColor: "var(--bg-subtle)",
                  borderColor: "var(--border-hairline)",
                }}
              >
                <Search size={13} style={{ color: "var(--ink-muted)" }} />
                <input
                  type="text"
                  value={searchQuery}
                  onChange={(e) => setSearchQuery(e.target.value)}
                  placeholder={t(locale, "toolbar.search_placeholder")}
                  className="bg-transparent outline-none text-[12px] w-full"
                  style={{ color: "var(--ink-primary)" }}
                />
                {searchQuery && (
                  <button
                    type="button"
                    onClick={() => setSearchQuery("")}
                    className="cursor-pointer"
                    style={{ color: "var(--ink-muted)" }}
                  >
                    <X size={12} />
                  </button>
                )}
              </div>

              <div
                className="flex items-center gap-1.5 px-2.5 h-8 rounded-lg border text-[11px]"
                style={{
                  backgroundColor: "var(--bg-subtle)",
                  borderColor: "var(--border-hairline)",
                  color: "var(--ink-secondary)",
                }}
              >
                <ArrowUpDown size={12} style={{ color: "var(--ink-muted)" }} />
                <select
                  value={sortKey}
                  onChange={(e) => setSortKey(e.target.value as SortKey)}
                  className="bg-transparent outline-none cursor-pointer text-[11px]"
                  style={{ color: "var(--ink-primary)" }}
                >
                  <option value="size_desc" style={{ backgroundColor: "var(--bg-surface)" }}>
                    {t(locale, "toolbar.sort.size_desc")}
                  </option>
                  <option value="modified_desc" style={{ backgroundColor: "var(--bg-surface)" }}>
                    {t(locale, "toolbar.sort.modified_desc")}
                  </option>
                  <option value="path_asc" style={{ backgroundColor: "var(--bg-surface)" }}>
                    {t(locale, "toolbar.sort.path_asc")}
                  </option>
                </select>
              </div>
            </div>

            <div className="flex items-center gap-2">
              <button
                type="button"
                onClick={toggleSelectAllVisible}
                disabled={visibleItems.length === 0 || isScanning}
                className="btn-base btn-secondary h-8 px-3 text-[11px]"
              >
                {allVisibleSelected ? <CheckSquare size={13} /> : <Square size={13} />}
                {allVisibleSelected
                  ? t(locale, "toolbar.deselect_all")
                  : t(locale, "toolbar.select_all")}
              </button>

              <button
                type="button"
                onClick={handleScanNow}
                disabled={isScanning || roots.length === 0}
                className="btn-base btn-secondary h-8 px-3 text-[11px]"
              >
                <RefreshCw size={13} className={isScanning ? "animate-spin" : ""} />
                {t(locale, "toolbar.rescan")}
              </button>

              <button
                type="button"
                onClick={() => setConfirmOpen(true)}
                disabled={selectedItems.length === 0 || isScanning || isDeleting}
                className="btn-base btn-primary h-8 px-3.5 text-[11px]"
              >
                <Trash2 size={13} />
                {t(locale, "toolbar.clean_selected")}
                {selectedItems.length > 0 && (
                  <span className="px-1.5 py-0.5 rounded bg-white/20 text-[10px]">
                    {formatBytes(selectedBytes)}
                  </span>
                )}
              </button>
            </div>
          </div>

          {/* Results List */}
          <div className="flex-1 overflow-y-auto p-4 space-y-2 zed-dot-grid">
            {isScanning ? (
              <div
                className="h-full flex flex-col items-center justify-center text-center p-8 rounded-xl border"
                style={{
                  backgroundColor: "var(--bg-surface)",
                  borderColor: "var(--border-hairline)",
                }}
              >
                <Loader2
                  size={28}
                  className="animate-spin mb-3"
                  style={{ color: "var(--zed-cobalt)" }}
                />
                <div
                  className="text-[14px] font-semibold"
                  style={{ color: "var(--ink-primary)" }}
                >
                  {t(locale, "scan.in_progress")}
                </div>
                <div
                  className="text-[12px] mt-1"
                  style={{ color: "var(--ink-secondary)" }}
                >
                  {t(locale, "scan.progress_sub", {
                    dirs: scanProgress?.scanned_dirs ?? 0,
                    found: scanProgress?.found_count ?? 0,
                  })}
                </div>
                {scanProgress?.current_path && (
                  <div
                    className="text-[11px] mt-2 max-w-[520px] truncate px-3 py-1 rounded border"
                    style={{
                      backgroundColor: "var(--bg-subtle)",
                      borderColor: "var(--border-hairline)",
                      color: "var(--ink-muted)",
                    }}
                  >
                    {scanProgress.current_path}
                  </div>
                )}
              </div>
            ) : visibleItems.length === 0 ? (
              <div
                className="h-full flex flex-col items-center justify-center text-center p-8 rounded-xl border"
                style={{
                  backgroundColor: "var(--bg-surface)",
                  borderColor: "var(--border-hairline)",
                }}
              >
                <div
                  className="w-11 h-11 rounded-xl flex items-center justify-center mb-3"
                  style={{
                    backgroundColor: "var(--zed-cobalt-soft)",
                    color: "var(--zed-cobalt)",
                  }}
                >
                  <Sparkles size={20} />
                </div>
                <div
                  className="text-[14px] font-semibold"
                  style={{ color: "var(--ink-primary)" }}
                >
                  {roots.length === 0
                    ? t(locale, "empty.no_roots.title")
                    : rootScopedItems.length === 0
                    ? t(locale, "empty.clean.title")
                    : t(locale, "empty.filtered.title")}
                </div>
                <p
                  className="text-[12px] mt-1 max-w-[420px]"
                  style={{ color: "var(--ink-muted)" }}
                >
                  {roots.length === 0
                    ? t(locale, "empty.no_roots.desc")
                    : rootScopedItems.length === 0
                    ? t(locale, "empty.clean.desc")
                    : t(locale, "empty.filtered.desc")}
                </p>
                {roots.length === 0 && (
                  <button
                    type="button"
                    onClick={handleAddWorkspace}
                    className="btn-base btn-primary h-8 px-4 text-[12px] mt-4"
                  >
                    <FolderPlus size={14} />
                    {t(locale, "empty.no_roots.cta")}
                  </button>
                )}
              </div>
            ) : (
              visibleItems.map((item) => {
                const checked = selectedIds.has(item.id);
                const style = CATEGORY_STYLE[item.category];
                const barPct = Math.max(
                  4,
                  Math.round((item.size_bytes / maxVisibleBytes) * 100)
                );

                return (
                  <div
                    key={item.id}
                    onClick={() => toggleItem(item.id)}
                    className="group rounded-xl border px-3.5 py-2.5 flex items-center gap-3 cursor-pointer transition-all"
                    style={{
                      backgroundColor: checked
                        ? "var(--bg-selected)"
                        : "var(--bg-surface)",
                      borderColor: checked
                        ? "var(--zed-cobalt)"
                        : "var(--border-hairline)",
                      boxShadow: "var(--shadow-card)",
                    }}
                  >
                    <div className="zed-checkbox shrink-0" data-checked={checked}>
                      {checked && <Check size={11} color="#FFFFFF" strokeWidth={3} />}
                    </div>

                    <div className="flex-1 min-w-0">
                      <div className="flex items-center gap-2 flex-wrap">
                        <span
                          className="text-[10px] font-semibold px-1.5 py-0.5 rounded"
                          style={{
                            backgroundColor: style.badgeBg,
                            color: style.badgeText,
                          }}
                        >
                          {t(locale, `cat.${item.category}.short` as TranslationKey)}
                        </span>
                        <span
                          className="text-[13px] font-semibold truncate"
                          style={{ color: "var(--ink-primary)" }}
                        >
                          {item.project_name}
                        </span>
                        <span
                          className="text-[11px] truncate"
                          style={{ color: "var(--ink-muted)" }}
                        >
                          {item.rel_path}
                        </span>
                      </div>

                      <div
                        className="flex items-center gap-3 mt-1 text-[10px]"
                        style={{ color: "var(--ink-muted)" }}
                      >
                        <span>
                          {t(locale, "item.files", {
                            count: formatNumber(item.file_count, locale),
                          })}
                        </span>
                        <span>•</span>
                        <span>
                          {t(locale, "item.modified", {
                            time: formatRelativeTime(item.modified_epoch_ms, locale),
                          })}
                        </span>
                      </div>
                    </div>

                    <div
                      className="flex items-center gap-1 opacity-0 group-hover:opacity-100 transition-opacity shrink-0"
                      onClick={(e) => e.stopPropagation()}
                    >
                      <button
                        type="button"
                        onClick={() => handleOpenExplorer(item.full_path)}
                        title={t(locale, "item.open_explorer")}
                        className="btn-base btn-ghost h-7 w-7 p-0"
                      >
                        <FolderOpen size={13} />
                      </button>
                      <button
                        type="button"
                        onClick={() => handleCopyPath(item.full_path)}
                        title={t(locale, "item.copy_path")}
                        className="btn-base btn-ghost h-7 w-7 p-0"
                      >
                        <Copy size={13} />
                      </button>
                    </div>

                    <div className="w-[116px] shrink-0 text-right">
                      <div
                        className="text-[13px] font-bold"
                        style={{ color: "var(--ink-primary)" }}
                      >
                        {formatBytes(item.size_bytes)}
                      </div>
                      <div
                        className="h-1.5 rounded-full overflow-hidden mt-1"
                        style={{ backgroundColor: "var(--bg-subtle)" }}
                      >
                        <div
                          className="h-full rounded-full transition-all duration-300"
                          style={{
                            width: `${barPct}%`,
                            backgroundColor: style.color,
                          }}
                        />
                      </div>
                    </div>
                  </div>
                );
              })
            )}
          </div>
        </main>
      </div>

      <ConfirmCleanModal
        open={confirmOpen}
        locale={locale}
        items={selectedItems}
        useRecycleBin={useRecycleBin}
        onChangeMode={setUseRecycleBin}
        isDeleting={isDeleting}
        progress={deleteProgress}
        onClose={() => setConfirmOpen(false)}
        onConfirm={handleConfirmDelete}
      />

      <AboutModal
        open={aboutOpen}
        locale={locale}
        meta={appMeta}
        updateInfo={updateInfo}
        isCheckingUpdate={isCheckingUpdate}
        isInstallingUpdate={isInstallingUpdate}
        updateProgress={updateProgress}
        onCheckUpdate={() => handleCheckUpdate(false)}
        onInstallUpdate={handleInstallUpdate}
        onOpenUrl={handleOpenUrl}
        onOpenFolder={handleOpenExplorer}
        onClose={() => setAboutOpen(false)}
      />

      <ToastContainer toasts={toasts} onDismiss={dismissToast} />
    </div>
  );
}

export default App;
