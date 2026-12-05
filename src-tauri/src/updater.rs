use futures_util::StreamExt;
use serde::Serialize;
use serde_json::Value;
use std::cmp::Ordering;
use std::fs::{self, File};
use std::io::{Read, Write};
use std::path::{Path, PathBuf};
use std::process::Stdio;
use std::time::{Duration, Instant};
use tauri::{AppHandle, Emitter};

pub const GITHUB_REPO: &str = "aozora-kenzu/Build-Cleaner";
pub const CURRENT_VERSION: &str = env!("CARGO_PKG_VERSION");

#[cfg(windows)]
use std::os::windows::process::CommandExt;

#[cfg(windows)]
const CREATE_NO_WINDOW: u32 = 0x08000000;
#[cfg(windows)]
const CREATE_NEW_PROCESS_GROUP: u32 = 0x00000200;

#[derive(Debug, Clone, Serialize)]
pub struct AppUpdateInfo {
    pub current_version: String,
    pub latest_version: Option<String>,
    pub update_available: bool,
    pub release_name: Option<String>,
    pub release_notes: Option<String>,
    pub release_url: String,
    pub published_at: Option<String>,
    pub asset_name: Option<String>,
    pub asset_url: Option<String>,
    pub asset_size: Option<u64>,
    pub status: String,
    pub message: String,
}

#[derive(Debug, Clone, Serialize)]
pub struct AppUpdateProgress {
    pub phase: String,
    pub downloaded_bytes: u64,
    pub total_bytes: Option<u64>,
    pub percent: Option<f64>,
    pub speed_bps: f64,
    pub message: String,
}

fn emit_progress(app: &AppHandle, progress: AppUpdateProgress) {
    let _ = app.emit("app-update-progress", progress);
}

pub fn compare_semver(a: &str, b: &str) -> Ordering {
    let parse = |raw: &str| -> (Vec<u64>, Option<String>) {
        let s = raw.trim().trim_start_matches(['v', 'V']);
        let s = s.split('+').next().unwrap_or("");
        let (core, pre) = match s.split_once('-') {
            Some((c, p)) => (c, Some(p.to_ascii_lowercase())),
            None => (s, None),
        };
        let nums = core
            .split('.')
            .map(|seg| {
                seg.chars()
                    .take_while(|c| c.is_ascii_digit())
                    .collect::<String>()
                    .parse::<u64>()
                    .unwrap_or(0)
            })
            .collect::<Vec<_>>();
        (nums, pre)
    };

    let (an, apre) = parse(a);
    let (bn, bpre) = parse(b);
    let len = an.len().max(bn.len());

    for i in 0..len {
        let av = *an.get(i).unwrap_or(&0);
        let bv = *bn.get(i).unwrap_or(&0);
        match av.cmp(&bv) {
            Ordering::Equal => {}
            ord => return ord,
        }
    }

    match (apre, bpre) {
        (None, None) => Ordering::Equal,
        (None, Some(_)) => Ordering::Greater,
        (Some(_), None) => Ordering::Less,
        (Some(ap), Some(bp)) => ap.cmp(&bp),
    }
}

pub fn pick_portable_asset(assets: &[Value]) -> Option<(String, String, Option<u64>)> {
    let entries: Vec<(String, String, Option<u64>)> = assets
        .iter()
        .filter_map(|a| {
            let name = a.get("name")?.as_str()?.trim().to_string();
            let url = a
                .get("browser_download_url")?
                .as_str()?
                .trim()
                .to_string();
            let size = a.get("size").and_then(|s| s.as_u64());
            if name.is_empty() || url.is_empty() {
                None
            } else {
                Some((name, url, size))
            }
        })
        .collect();

    if let Some(hit) = entries.iter().find(|(n, _, _)| {
        let l = n.to_ascii_lowercase();
        l.ends_with(".exe") && (l.contains("build-cleaner") || l.contains("buildcleaner"))
    }) {
        return Some(hit.clone());
    }

    if let Some(hit) = entries
        .iter()
        .find(|(n, _, _)| n.to_ascii_lowercase().ends_with(".exe"))
    {
        return Some(hit.clone());
    }

    if let Some(hit) = entries.iter().find(|(n, _, _)| {
        let l = n.to_ascii_lowercase();
        l.ends_with(".zip")
            && (l.contains("build-cleaner")
                || l.contains("buildcleaner")
                || l.contains("portable")
                || l.contains("win"))
    }) {
        return Some(hit.clone());
    }

    None
}

fn github_client() -> reqwest::Client {
    reqwest::Client::builder()
        .user_agent(format!("Build-Cleaner/{CURRENT_VERSION}"))
        .timeout(Duration::from_secs(20))
        .build()
        .unwrap_or_else(|_| reqwest::Client::new())
}

fn base_releases_url() -> String {
    format!("https://api.github.com/repos/{GITHUB_REPO}/releases")
}

fn default_release_page() -> String {
    format!("https://github.com/{GITHUB_REPO}/releases")
}

fn error_info(message: String) -> AppUpdateInfo {
    AppUpdateInfo {
        current_version: CURRENT_VERSION.to_string(),
        latest_version: None,
        update_available: false,
        release_name: None,
        release_notes: None,
        release_url: default_release_page(),
        published_at: None,
        asset_name: None,
        asset_url: None,
        asset_size: None,
        status: "error".to_string(),
        message,
    }
}

pub async fn check_for_app_update() -> AppUpdateInfo {
    let client = github_client();
    let latest_url = format!("{}/latest", base_releases_url());

    let resp = match client
        .get(&latest_url)
        .header("Accept", "application/vnd.github+json")
        .send()
        .await
    {
        Ok(r) => r,
        Err(e) => return error_info(format!("Network error checking {GITHUB_REPO} releases: {e}")),
    };

    let release_json: Option<Value> = if resp.status() == reqwest::StatusCode::NOT_FOUND {
        match client
            .get(format!("{}?per_page=1", base_releases_url()))
            .header("Accept", "application/vnd.github+json")
            .send()
            .await
        {
            Ok(list_resp) if list_resp.status().is_success() => {
                match list_resp.json::<Vec<Value>>().await {
                    Ok(items) => items
                        .into_iter()
                        .find(|v| !v.get("draft").and_then(|d| d.as_bool()).unwrap_or(false)),
                    Err(_) => None,
                }
            }
            Ok(list_resp) if list_resp.status() == reqwest::StatusCode::NOT_FOUND => None,
            Ok(list_resp) => {
                return error_info(format!(
                    "GitHub API returned HTTP {} while querying releases.",
                    list_resp.status()
                ));
            }
            Err(e) => {
                return error_info(format!("Network error checking releases list: {e}"));
            }
        }
    } else if !resp.status().is_success() {
        return error_info(format!("GitHub API returned HTTP {}.", resp.status()));
    } else {
        match resp.json::<Value>().await {
            Ok(v) => Some(v),
            Err(e) => return error_info(format!("Failed to parse GitHub release metadata: {e}")),
        }
    };

    let Some(rel) = release_json else {
        return AppUpdateInfo {
            current_version: CURRENT_VERSION.to_string(),
            latest_version: None,
            update_available: false,
            release_name: None,
            release_notes: None,
            release_url: default_release_page(),
            published_at: None,
            asset_name: None,
            asset_url: None,
            asset_size: None,
            status: "no_releases".to_string(),
            message: format!("No published releases found yet on {GITHUB_REPO}."),
        };
    };

    let tag = rel
        .get("tag_name")
        .and_then(|v| v.as_str())
        .unwrap_or("")
        .trim()
        .to_string();
    let normalized_latest = tag.trim_start_matches(['v', 'V']).to_string();
    let release_name = rel
        .get("name")
        .and_then(|v| v.as_str())
        .map(|s| s.trim().to_string())
        .filter(|s| !s.is_empty());
    let release_notes = rel
        .get("body")
        .and_then(|v| v.as_str())
        .map(|s| s.trim().to_string())
        .filter(|s| !s.is_empty());
    let release_url = rel
        .get("html_url")
        .and_then(|v| v.as_str())
        .map(|s| s.trim().to_string())
        .filter(|s| !s.is_empty())
        .unwrap_or_else(default_release_page);
    let published_at = rel
        .get("published_at")
        .and_then(|v| v.as_str())
        .map(|s| s.trim().to_string());

    let assets = rel
        .get("assets")
        .and_then(|v| v.as_array())
        .map(|v| v.as_slice())
        .unwrap_or(&[]);
    let picked = pick_portable_asset(assets);

    let update_available =
        !normalized_latest.is_empty() && compare_semver(&normalized_latest, CURRENT_VERSION) == Ordering::Greater;

    let (status, message) = if update_available {
        (
            "update_available".to_string(),
            format!("New version v{normalized_latest} is available (current v{CURRENT_VERSION})."),
        )
    } else {
        (
            "up_to_date".to_string(),
            format!("You are running the latest version (v{CURRENT_VERSION})."),
        )
    };

    AppUpdateInfo {
        current_version: CURRENT_VERSION.to_string(),
        latest_version: if normalized_latest.is_empty() {
            None
        } else {
            Some(normalized_latest)
        },
        update_available,
        release_name,
        release_notes,
        release_url,
        published_at,
        asset_name: picked.as_ref().map(|p| p.0.clone()),
        asset_url: picked.as_ref().map(|p| p.1.clone()),
        asset_size: picked.and_then(|p| p.2),
        status,
        message,
    }
}

fn verify_pe_binary(path: &Path) -> Result<(), String> {
    let meta = fs::metadata(path).map_err(|e| format!("Failed reading downloaded binary: {e}"))?;
    if meta.len() < 65_536 {
        return Err("Downloaded binary is unexpectedly small or incomplete.".to_string());
    }
    let mut f = File::open(path).map_err(|e| format!("Failed opening downloaded binary: {e}"))?;
    let mut header = [0u8; 2];
    f.read_exact(&mut header)
        .map_err(|e| format!("Failed reading PE header: {e}"))?;
    if &header != b"MZ" {
        return Err("Downloaded file is not a valid Windows executable (missing MZ header).".to_string());
    }
    Ok(())
}

fn find_largest_exe_recursive(dir: &Path) -> Option<PathBuf> {
    let mut best: Option<(u64, PathBuf)> = None;
    let mut stack = vec![dir.to_path_buf()];
    while let Some(curr) = stack.pop() {
        let Ok(entries) = fs::read_dir(&curr) else {
            continue;
        };
        for entry in entries.flatten() {
            let p = entry.path();
            if p.is_dir() {
                stack.push(p);
            } else if p
                .extension()
                .and_then(|e| e.to_str())
                .map(|e| e.eq_ignore_ascii_case("exe"))
                .unwrap_or(false)
            {
                let size = entry.metadata().map(|m| m.len()).unwrap_or(0);
                if best.as_ref().map(|(b, _)| size > *b).unwrap_or(true) {
                    best = Some((size, p));
                }
            }
        }
    }
    best.map(|(_, p)| p)
}

pub async fn download_and_apply_update(
    app: AppHandle,
    asset_url: String,
    asset_name: String,
) -> Result<(), String> {
    let current_exe =
        std::env::current_exe().map_err(|e| format!("Cannot resolve current executable path: {e}"))?;
    let exe_dir = current_exe
        .parent()
        .ok_or_else(|| "Cannot resolve executable directory.".to_string())?
        .to_path_buf();

    let download_path = exe_dir.join(format!("{asset_name}.part"));
    let new_exe_path = exe_dir.join("build-cleaner.new.exe");
    let _ = fs::remove_file(&download_path);
    let _ = fs::remove_file(&new_exe_path);

    emit_progress(
        &app,
        AppUpdateProgress {
            phase: "downloading".into(),
            downloaded_bytes: 0,
            total_bytes: None,
            percent: Some(0.0),
            speed_bps: 0.0,
            message: format!("Connecting to download {asset_name}..."),
        },
    );

    let client = reqwest::Client::builder()
        .user_agent(format!("Build-Cleaner/{CURRENT_VERSION}"))
        .timeout(Duration::from_secs(300))
        .build()
        .map_err(|e| format!("Failed initializing HTTP client: {e}"))?;

    let resp = client
        .get(&asset_url)
        .send()
        .await
        .map_err(|e| format!("Failed downloading update: {e}"))?;

    if !resp.status().is_success() {
        return Err(format!("Update server returned HTTP {}.", resp.status()));
    }

    let total_bytes = resp.content_length();
    let mut file = File::create(&download_path)
        .map_err(|e| format!("Failed creating temporary download file: {e}"))?;

    let mut stream = resp.bytes_stream();
    let mut downloaded: u64 = 0;
    let started = Instant::now();
    let mut last_emit = Instant::now();

    while let Some(chunk_res) = stream.next().await {
        let chunk = chunk_res.map_err(|e| {
            let _ = fs::remove_file(&download_path);
            format!("Download stream interrupted: {e}")
        })?;
        file.write_all(&chunk).map_err(|e| {
            let _ = fs::remove_file(&download_path);
            format!("Failed writing update chunk: {e}")
        })?;
        downloaded += chunk.len() as u64;

        if last_emit.elapsed() >= Duration::from_millis(120) {
            let secs = started.elapsed().as_secs_f64().max(0.05);
            let speed_bps = downloaded as f64 / secs;
            let percent = total_bytes.map(|t| {
                if t == 0 {
                    0.0
                } else {
                    ((downloaded as f64 / t as f64) * 100.0).min(100.0)
                }
            });
            emit_progress(
                &app,
                AppUpdateProgress {
                    phase: "downloading".into(),
                    downloaded_bytes: downloaded,
                    total_bytes,
                    percent,
                    speed_bps,
                    message: format!("Downloading {asset_name}..."),
                },
            );
            last_emit = Instant::now();
        }
    }

    file.flush()
        .map_err(|e| format!("Failed flushing downloaded file: {e}"))?;
    drop(file);

    emit_progress(
        &app,
        AppUpdateProgress {
            phase: "verifying".into(),
            downloaded_bytes: downloaded,
            total_bytes: total_bytes.or(Some(downloaded)),
            percent: Some(100.0),
            speed_bps: 0.0,
            message: "Verifying downloaded portable binary...".into(),
        },
    );

    if asset_name.to_ascii_lowercase().ends_with(".zip") {
        let extract_dir =
            std::env::temp_dir().join(format!("build_cleaner_extract_{}", std::process::id()));
        let _ = fs::remove_dir_all(&extract_dir);
        fs::create_dir_all(&extract_dir)
            .map_err(|e| format!("Failed creating temp extract directory: {e}"))?;

        let d_esc = download_path.to_string_lossy().replace('\'', "''");
        let e_esc = extract_dir.to_string_lossy().replace('\'', "''");
        let ps_cmd = format!(
            "Expand-Archive -LiteralPath '{d_esc}' -DestinationPath '{e_esc}' -Force"
        );

        let output = tauri::async_runtime::spawn_blocking(move || {
            let mut cmd = std::process::Command::new("powershell.exe");
            cmd.args(["-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", &ps_cmd]);
            #[cfg(windows)]
            cmd.creation_flags(CREATE_NO_WINDOW);
            cmd.output()
        })
        .await
        .map_err(|e| format!("Extract task error: {e}"))?
        .map_err(|e| format!("Failed running PowerShell Expand-Archive: {e}"))?;

        let _ = fs::remove_file(&download_path);

        if !output.status.success() {
            let _ = fs::remove_dir_all(&extract_dir);
            let stderr = String::from_utf8_lossy(&output.stderr);
            return Err(format!("Failed extracting release archive: {}", stderr.trim()));
        }

        let found_exe = find_largest_exe_recursive(&extract_dir).ok_or_else(|| {
            let _ = fs::remove_dir_all(&extract_dir);
            "Release archive did not contain build-cleaner.exe.".to_string()
        })?;
        verify_pe_binary(&found_exe)?;
        fs::copy(&found_exe, &new_exe_path)
            .map_err(|e| format!("Failed staging new executable: {e}"))?;
        let _ = fs::remove_dir_all(&extract_dir);
    } else {
        if let Err(e) = verify_pe_binary(&download_path) {
            let _ = fs::remove_file(&download_path);
            return Err(e);
        }
        fs::rename(&download_path, &new_exe_path)
            .map_err(|e| format!("Failed staging new executable: {e}"))?;
    }

    emit_progress(
        &app,
        AppUpdateProgress {
            phase: "installing".into(),
            downloaded_bytes: downloaded,
            total_bytes: Some(downloaded),
            percent: Some(100.0),
            speed_bps: 0.0,
            message: "Scheduling portable executable replacement...".into(),
        },
    );

    let pid = std::process::id();
    let script_path =
        std::env::temp_dir().join(format!("build_cleaner_self_update_{pid}.cmd"));
    let target_exe_str = current_exe.to_string_lossy().to_string();
    let new_exe_str = new_exe_path.to_string_lossy().to_string();
    let backup_exe_str = format!("{target_exe_str}.old");
    let work_dir_str = exe_dir.to_string_lossy().to_string();

    let script_content = format!(
        "@echo off\r\n\
setlocal EnableExtensions\r\n\
set \"OLD_PID={pid}\"\r\n\
set \"TARGET_EXE={target_exe_str}\"\r\n\
set \"NEW_EXE={new_exe_str}\"\r\n\
set \"BACKUP_EXE={backup_exe_str}\"\r\n\
set \"WORK_DIR={work_dir_str}\"\r\n\
\r\n\
set /a WAIT_COUNT=0\r\n\
:wait_loop\r\n\
tasklist /NH /FI \"PID eq %OLD_PID%\" 2>nul | find /I \"%OLD_PID%\" >nul\r\n\
if errorlevel 1 goto do_swap\r\n\
set /a WAIT_COUNT+=1\r\n\
if %WAIT_COUNT% GEQ 50 goto do_swap\r\n\
ping 127.0.0.1 -n 2 >nul\r\n\
goto wait_loop\r\n\
\r\n\
:do_swap\r\n\
set /a SWAP_TRY=0\r\n\
:swap_loop\r\n\
if exist \"%BACKUP_EXE%\" del /f /q \"%BACKUP_EXE%\" >nul 2>nul\r\n\
if exist \"%TARGET_EXE%\" move /Y \"%TARGET_EXE%\" \"%BACKUP_EXE%\" >nul 2>nul\r\n\
if exist \"%NEW_EXE%\" move /Y \"%NEW_EXE%\" \"%TARGET_EXE%\" >nul 2>nul\r\n\
if exist \"%TARGET_EXE%\" if not exist \"%NEW_EXE%\" goto swap_ok\r\n\
set /a SWAP_TRY+=1\r\n\
if %SWAP_TRY% GEQ 20 goto swap_fail\r\n\
ping 127.0.0.1 -n 2 >nul\r\n\
goto swap_loop\r\n\
\r\n\
:swap_ok\r\n\
if exist \"%BACKUP_EXE%\" del /f /q \"%BACKUP_EXE%\" >nul 2>nul\r\n\
start \"\" /D \"%WORK_DIR%\" \"%TARGET_EXE%\"\r\n\
goto cleanup\r\n\
\r\n\
:swap_fail\r\n\
if not exist \"%TARGET_EXE%\" if exist \"%BACKUP_EXE%\" move /Y \"%BACKUP_EXE%\" \"%TARGET_EXE%\" >nul 2>nul\r\n\
if exist \"%TARGET_EXE%\" start \"\" /D \"%WORK_DIR%\" \"%TARGET_EXE%\"\r\n\
\r\n\
:cleanup\r\n\
(goto) 2>nul & del /f /q \"%~f0\"\r\n"
    );
    fs::write(&script_path, script_content)
        .map_err(|e| format!("Failed writing self-update helper script: {e}"))?;

    emit_progress(
        &app,
        AppUpdateProgress {
            phase: "restarting".into(),
            downloaded_bytes: downloaded,
            total_bytes: Some(downloaded),
            percent: Some(100.0),
            speed_bps: 0.0,
            message: "Restarting Build-Cleaner with the new version...".into(),
        },
    );

    let mut cmd = std::process::Command::new("cmd.exe");
    cmd.args(["/C", &script_path.to_string_lossy()]);
    cmd.stdin(Stdio::null())
        .stdout(Stdio::null())
        .stderr(Stdio::null());
    #[cfg(windows)]
    cmd.creation_flags(CREATE_NO_WINDOW | CREATE_NEW_PROCESS_GROUP);

    cmd.spawn()
        .map_err(|e| format!("Failed launching self-update helper: {e}"))?;

    let app_exit = app.clone();
    std::thread::spawn(move || {
        std::thread::sleep(Duration::from_millis(250));
        app_exit.exit(0);
        std::thread::sleep(Duration::from_millis(400));
        std::process::exit(0);
    });

    Ok(())
}
