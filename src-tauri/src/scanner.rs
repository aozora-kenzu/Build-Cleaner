use rayon::prelude::*;
use serde::{Deserialize, Serialize};
use std::collections::HashSet;
use std::fs;
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicUsize, Ordering};
use std::sync::Arc;
use std::time::{Instant, UNIX_EPOCH};
use tauri::{AppHandle, Emitter};

#[derive(Debug, Clone, Copy, Serialize, Deserialize, PartialEq, Eq, Hash)]
#[serde(rename_all = "snake_case")]
pub enum CacheCategory {
    RustTauri,
    DotNet,
    DotNetArtifacts,
    JsCache,
    PythonCache,
    NodeModules,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct CacheItem {
    pub id: String,
    pub root: String,
    pub rel_path: String,
    pub full_path: String,
    pub project_name: String,
    pub category: CacheCategory,
    pub size_bytes: u64,
    pub file_count: u64,
    pub modified_epoch_ms: u64,
}

#[derive(Debug, Clone, Serialize)]
pub struct ScanProgress {
    pub scanned_dirs: usize,
    pub found_count: usize,
    pub current_path: String,
}

#[derive(Debug, Clone, Serialize)]
pub struct ScanReport {
    pub items: Vec<CacheItem>,
    pub total_bytes: u64,
    pub total_files: u64,
    pub duration_ms: u64,
    pub scanned_roots: Vec<String>,
}

#[derive(Debug, Clone, Deserialize)]
pub struct DeleteTarget {
    pub full_path: String,
    pub size_bytes: u64,
}

#[derive(Debug, Clone, Serialize)]
pub struct DeleteProgress {
    pub completed: usize,
    pub total: usize,
    pub current_path: String,
    pub freed_bytes: u64,
}

#[derive(Debug, Clone, Serialize)]
pub struct DeleteFailure {
    pub full_path: String,
    pub reason: String,
}

#[derive(Debug, Clone, Serialize)]
pub struct DeleteReport {
    pub deleted_count: usize,
    pub freed_bytes: u64,
    pub failed: Vec<DeleteFailure>,
    pub duration_ms: u64,
    pub used_recycle_bin: bool,
}

struct DiscoveredDir {
    root: String,
    full_path: PathBuf,
    rel_path: String,
    project_name: String,
    category: CacheCategory,
}

fn is_reparse_or_symlink(path: &Path) -> bool {
    let Ok(meta) = fs::symlink_metadata(path) else {
        return true;
    };
    if meta.file_type().is_symlink() {
        return true;
    }
    #[cfg(windows)]
    {
        use std::os::windows::fs::MetadataExt;
        const FILE_ATTRIBUTE_REPARSE_POINT: u32 = 0x0400;
        if meta.file_attributes() & FILE_ATTRIBUTE_REPARSE_POINT != 0 {
            return true;
        }
    }
    false
}

fn has_sibling_file(parent: &Path, exact_names: &[&str], extensions: &[&str]) -> bool {
    let Ok(entries) = fs::read_dir(parent) else {
        return false;
    };
    for entry in entries.flatten() {
        let Ok(ft) = entry.file_type() else {
            continue;
        };
        if !ft.is_file() {
            continue;
        }
        let name = entry.file_name();
        let name_str = name.to_string_lossy();
        if exact_names
            .iter()
            .any(|exact| name_str.eq_ignore_ascii_case(exact))
        {
            return true;
        }
        if let Some(ext) = Path::new(name_str.as_ref()).extension().and_then(|e| e.to_str()) {
            if extensions.iter().any(|wanted| ext.eq_ignore_ascii_case(wanted)) {
                return true;
            }
        }
    }
    false
}

fn classify_dir(dir_name: &str, parent_dir: &Path) -> Option<CacheCategory> {
    if dir_name.eq_ignore_ascii_case("target") {
        if has_sibling_file(parent_dir, &["Cargo.toml"], &[]) {
            return Some(CacheCategory::RustTauri);
        }
        return None;
    }

    if dir_name.eq_ignore_ascii_case("bin") || dir_name.eq_ignore_ascii_case("obj") {
        if has_sibling_file(parent_dir, &[], &["csproj", "fsproj", "vbproj"]) {
            return Some(CacheCategory::DotNet);
        }
        return None;
    }

    if dir_name.eq_ignore_ascii_case("artifacts") {
        if has_sibling_file(parent_dir, &["global.json"], &["sln", "csproj"]) {
            return Some(CacheCategory::DotNetArtifacts);
        }
        let src_dir = parent_dir.join("src");
        if src_dir.is_dir() && has_sibling_file(&src_dir, &[], &["sln"]) {
            return Some(CacheCategory::DotNetArtifacts);
        }
        return None;
    }

    if [
        ".turbo",
        ".parcel-cache",
        ".vite",
        ".next",
        ".nuxt",
    ]
    .iter()
    .any(|n| dir_name.eq_ignore_ascii_case(n))
    {
        return Some(CacheCategory::JsCache);
    }

    if ["__pycache__", ".pytest_cache"]
        .iter()
        .any(|n| dir_name.eq_ignore_ascii_case(n))
    {
        return Some(CacheCategory::PythonCache);
    }

    None
}

fn derive_rel_and_project(root: &Path, full_path: &Path) -> (String, String) {
    let rel = full_path
        .strip_prefix(root)
        .map(|p| p.to_string_lossy().to_string())
        .unwrap_or_else(|_| full_path.to_string_lossy().to_string());

    let project_name = rel
        .split(['\\', '/'])
        .next()
        .filter(|s| !s.is_empty())
        .map(|s| s.to_string())
        .unwrap_or_else(|| {
            root.file_name()
                .map(|n| n.to_string_lossy().to_string())
                .unwrap_or_else(|| root.to_string_lossy().to_string())
        });

    (rel, project_name)
}

fn measure_dir(root_path: &Path) -> (u64, u64, u64) {
    let mut total_bytes = 0u64;
    let mut file_count = 0u64;
    let mut latest_ms = 0u64;

    if let Ok(meta) = fs::symlink_metadata(root_path) {
        if let Ok(mtime) = meta.modified() {
            if let Ok(dur) = mtime.duration_since(UNIX_EPOCH) {
                latest_ms = dur.as_millis() as u64;
            }
        }
    }

    let mut stack = vec![root_path.to_path_buf()];
    while let Some(dir) = stack.pop() {
        let Ok(entries) = fs::read_dir(&dir) else {
            continue;
        };
        for entry in entries.flatten() {
            let path = entry.path();
            let Ok(meta) = fs::symlink_metadata(&path) else {
                continue;
            };
            if meta.file_type().is_symlink() {
                continue;
            }
            #[cfg(windows)]
            {
                use std::os::windows::fs::MetadataExt;
                const FILE_ATTRIBUTE_REPARSE_POINT: u32 = 0x0400;
                if meta.file_attributes() & FILE_ATTRIBUTE_REPARSE_POINT != 0 {
                    continue;
                }
            }

            if let Ok(mtime) = meta.modified() {
                if let Ok(dur) = mtime.duration_since(UNIX_EPOCH) {
                    let ms = dur.as_millis() as u64;
                    if ms > latest_ms {
                        latest_ms = ms;
                    }
                }
            }

            if meta.is_dir() {
                stack.push(path);
            } else if meta.is_file() {
                total_bytes = total_bytes.saturating_add(meta.len());
                file_count = file_count.saturating_add(1);
            }
        }
    }

    (total_bytes, file_count, latest_ms)
}

pub fn scan_roots(
    app: &AppHandle,
    roots: Vec<String>,
    include_node_modules: bool,
) -> ScanReport {
    let started = Instant::now();
    let mut unique_roots = Vec::new();
    let mut seen_roots = HashSet::new();

    for raw in roots {
        let trimmed = raw.trim();
        if trimmed.is_empty() {
            continue;
        }
        let pb = PathBuf::from(trimmed);
        if !pb.is_dir() {
            continue;
        }
        let key = pb.to_string_lossy().to_lowercase();
        if seen_roots.insert(key) {
            unique_roots.push(pb);
        }
    }

    let mut discovered = Vec::new();
    let mut seen_paths = HashSet::new();
    let mut scanned_dirs: usize = 0;

    for root in &unique_roots {
        let root_str = root.to_string_lossy().to_string();
        let mut stack = vec![root.clone()];

        while let Some(current) = stack.pop() {
            scanned_dirs += 1;
            if scanned_dirs % 64 == 0 {
                let _ = app.emit(
                    "scan-progress",
                    ScanProgress {
                        scanned_dirs,
                        found_count: discovered.len(),
                        current_path: current.to_string_lossy().to_string(),
                    },
                );
            }

            let Ok(entries) = fs::read_dir(&current) else {
                continue;
            };

            for entry in entries.flatten() {
                let path = entry.path();
                if is_reparse_or_symlink(&path) {
                    continue;
                }
                let Ok(ft) = entry.file_type() else {
                    continue;
                };
                if !ft.is_dir() {
                    continue;
                }

                let dir_name = entry.file_name();
                let name = dir_name.to_string_lossy();

                if name.eq_ignore_ascii_case(".git") {
                    continue;
                }

                if name.eq_ignore_ascii_case("node_modules") {
                    if include_node_modules {
                        let key = path.to_string_lossy().to_lowercase();
                        if seen_paths.insert(key) {
                            let (rel_path, project_name) = derive_rel_and_project(root, &path);
                            discovered.push(DiscoveredDir {
                                root: root_str.clone(),
                                full_path: path,
                                rel_path,
                                project_name,
                                category: CacheCategory::NodeModules,
                            });
                        }
                    } else {
                        let nm_cache = path.join(".cache");
                        if nm_cache.is_dir() && !is_reparse_or_symlink(&nm_cache) {
                            let key = nm_cache.to_string_lossy().to_lowercase();
                            if seen_paths.insert(key) {
                                let (rel_path, project_name) =
                                    derive_rel_and_project(root, &nm_cache);
                                discovered.push(DiscoveredDir {
                                    root: root_str.clone(),
                                    full_path: nm_cache,
                                    rel_path,
                                    project_name,
                                    category: CacheCategory::JsCache,
                                });
                            }
                        }
                    }
                    continue;
                }

                if let Some(category) = classify_dir(&name, &current) {
                    let key = path.to_string_lossy().to_lowercase();
                    if seen_paths.insert(key) {
                        let (rel_path, project_name) = derive_rel_and_project(root, &path);
                        discovered.push(DiscoveredDir {
                            root: root_str.clone(),
                            full_path: path,
                            rel_path,
                            project_name,
                            category,
                        });
                    }
                    continue;
                }

                stack.push(path);
            }
        }
    }

    let _ = app.emit(
        "scan-progress",
        ScanProgress {
            scanned_dirs,
            found_count: discovered.len(),
            current_path: "Menghitung ukuran file...".to_string(),
        },
    );

    let mut items: Vec<CacheItem> = discovered
        .into_par_iter()
        .map(|d| {
            let (size_bytes, file_count, modified_epoch_ms) = measure_dir(&d.full_path);
            let full_path = d.full_path.to_string_lossy().to_string();
            CacheItem {
                id: full_path.to_lowercase(),
                root: d.root,
                rel_path: d.rel_path,
                full_path,
                project_name: d.project_name,
                category: d.category,
                size_bytes,
                file_count,
                modified_epoch_ms,
            }
        })
        .collect();

    items.sort_by(|a, b| b.size_bytes.cmp(&a.size_bytes));

    let total_bytes: u64 = items.iter().map(|i| i.size_bytes).sum();
    let total_files: u64 = items.iter().map(|i| i.file_count).sum();

    ScanReport {
        items,
        total_bytes,
        total_files,
        duration_ms: started.elapsed().as_millis() as u64,
        scanned_roots: unique_roots
            .iter()
            .map(|p| p.to_string_lossy().to_string())
            .collect(),
    }
}

#[cfg(windows)]
fn to_long_path(path: &Path) -> PathBuf {
    let s = path.to_string_lossy();
    if s.starts_with(r"\\?\") {
        path.to_path_buf()
    } else if let Some(stripped) = s.strip_prefix(r"\\") {
        PathBuf::from(format!(r"\\?\UNC\{}", stripped))
    } else {
        PathBuf::from(format!(r"\\?\{}", s))
    }
}

#[cfg(not(windows))]
fn to_long_path(path: &Path) -> PathBuf {
    path.to_path_buf()
}

fn clear_readonly_recursive(path: &Path) {
    let mut stack = vec![path.to_path_buf()];
    while let Some(current) = stack.pop() {
        if let Ok(meta) = fs::symlink_metadata(&current) {
            let mut perms = meta.permissions();
            if perms.readonly() {
                perms.set_readonly(false);
                let _ = fs::set_permissions(&current, perms);
            }
            if meta.is_dir() {
                if let Ok(entries) = fs::read_dir(&current) {
                    for entry in entries.flatten() {
                        stack.push(entry.path());
                    }
                }
            }
        }
    }
}

fn remove_dir_permanently(path: &Path) -> Result<(), String> {
    let long_path = to_long_path(path);
    match fs::remove_dir_all(&long_path) {
        Ok(()) => Ok(()),
        Err(first_err) => {
            clear_readonly_recursive(&long_path);
            fs::remove_dir_all(&long_path).map_err(|second_err| {
                format!("{} (retry: {})", first_err, second_err)
            })
        }
    }
}

pub fn delete_items(
    app: &AppHandle,
    targets: Vec<DeleteTarget>,
    use_recycle_bin: bool,
) -> DeleteReport {
    let started = Instant::now();
    let total = targets.len();
    let completed = Arc::new(AtomicUsize::new(0));
    let mut deleted_count = 0usize;
    let mut freed_bytes = 0u64;
    let mut failed = Vec::new();

    for target in targets {
        let path = Path::new(&target.full_path);
        let result = if !path.exists() {
            Ok(())
        } else if use_recycle_bin {
            trash::delete(path).map_err(|e| e.to_string())
        } else {
            remove_dir_permanently(path)
        };

        match result {
            Ok(()) => {
                deleted_count += 1;
                freed_bytes = freed_bytes.saturating_add(target.size_bytes);
            }
            Err(reason) => {
                failed.push(DeleteFailure {
                    full_path: target.full_path.clone(),
                    reason,
                });
            }
        }

        let done = completed.fetch_add(1, Ordering::SeqCst) + 1;
        let _ = app.emit(
            "delete-progress",
            DeleteProgress {
                completed: done,
                total,
                current_path: target.full_path,
                freed_bytes,
            },
        );
    }

    DeleteReport {
        deleted_count,
        freed_bytes,
        failed,
        duration_ms: started.elapsed().as_millis() as u64,
        used_recycle_bin: use_recycle_bin,
    }
}
