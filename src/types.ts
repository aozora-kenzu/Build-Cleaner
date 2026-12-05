export type CacheCategory =
  | "rust_tauri"
  | "dot_net"
  | "dot_net_artifacts"
  | "js_cache"
  | "python_cache"
  | "node_modules";

export interface CacheItem {
  id: string;
  root: string;
  rel_path: string;
  full_path: string;
  project_name: string;
  category: CacheCategory;
  size_bytes: number;
  file_count: number;
  modified_epoch_ms: number;
}

export interface ScanProgress {
  scanned_dirs: number;
  found_count: number;
  current_path: string;
}

export interface ScanReport {
  items: CacheItem[];
  total_bytes: number;
  total_files: number;
  duration_ms: number;
  scanned_roots: string[];
}

export interface DeleteTarget {
  full_path: string;
  size_bytes: number;
}

export interface DeleteProgress {
  completed: number;
  total: number;
  current_path: string;
  freed_bytes: number;
}

export interface DeleteFailure {
  full_path: string;
  reason: string;
}

export interface DeleteReport {
  deleted_count: number;
  freed_bytes: number;
  failed: DeleteFailure[];
  duration_ms: number;
  used_recycle_bin: boolean;
}

export interface AppMeta {
  version: string;
  developer: string;
  email: string;
  website: string;
  telegram: string;
  github_repo: string;
  license: string;
  built_with: string;
  app_dir: string;
  data_dir: string;
}

export interface AppUpdateInfo {
  current_version: string;
  latest_version: string | null;
  update_available: boolean;
  release_name: string | null;
  release_notes: string | null;
  release_url: string;
  published_at: string | null;
  asset_name: string | null;
  asset_url: string | null;
  asset_size: number | null;
  status: "up_to_date" | "update_available" | "no_releases" | "error";
  message: string;
}

export interface AppUpdateProgress {
  phase: "downloading" | "verifying" | "installing" | "restarting";
  downloaded_bytes: number;
  total_bytes: number | null;
  percent: number | null;
  speed_bps: number;
  message: string;
}

export interface ToastItem {
  id: string;
  variant: "success" | "error" | "info" | "warning";
  title: string;
  description?: string;
  durationMs: number;
  actionLabel?: string;
  onAction?: () => void;
}

export type SortKey = "size_desc" | "modified_desc" | "path_asc";

export interface CategoryStyle {
  key: CacheCategory;
  color: string;
  badgeBg: string;
  badgeText: string;
}

export const CATEGORY_STYLE: Record<CacheCategory, CategoryStyle> = {
  rust_tauri: {
    key: "rust_tauri",
    color: "#E05A2B",
    badgeBg: "rgba(224, 90, 43, 0.12)",
    badgeText: "#C84B1E",
  },
  dot_net: {
    key: "dot_net",
    color: "#084CCF",
    badgeBg: "rgba(8, 76, 207, 0.11)",
    badgeText: "#084CCF",
  },
  dot_net_artifacts: {
    key: "dot_net_artifacts",
    color: "#6D28D9",
    badgeBg: "rgba(109, 40, 217, 0.11)",
    badgeText: "#6D28D9",
  },
  js_cache: {
    key: "js_cache",
    color: "#D97706",
    badgeBg: "rgba(217, 119, 6, 0.12)",
    badgeText: "#B45309",
  },
  python_cache: {
    key: "python_cache",
    color: "#0F9D58",
    badgeBg: "rgba(15, 157, 88, 0.12)",
    badgeText: "#0D8249",
  },
  node_modules: {
    key: "node_modules",
    color: "#64748B",
    badgeBg: "rgba(100, 116, 139, 0.14)",
    badgeText: "#475569",
  },
};

export const CATEGORY_ORDER: CacheCategory[] = [
  "rust_tauri",
  "dot_net",
  "dot_net_artifacts",
  "js_cache",
  "python_cache",
  "node_modules",
];
