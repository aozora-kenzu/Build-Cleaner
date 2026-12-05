pub mod scanner;
pub mod storage;
pub mod updater;

use scanner::{DeleteReport, DeleteTarget, ScanReport};
use std::path::Path;
use std::process::Command;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};
use storage::{AppMeta, PortablePaths, WindowState};
use tauri::{window::Color, AppHandle, Manager, State, WebviewUrl, WebviewWindowBuilder, WindowEvent};
use tauri_plugin_opener::OpenerExt;
use updater::AppUpdateInfo;

pub struct AppRuntimeState {
    pub storage: Arc<PortablePaths>,
    pub window_state: Mutex<WindowState>,
    pub initial_maximized: AtomicBool,
    pub window_ready: AtomicBool,
}

#[tauri::command]
async fn scan_directories(
    app: AppHandle,
    roots: Vec<String>,
    include_node_modules: bool,
) -> Result<ScanReport, String> {
    tauri::async_runtime::spawn_blocking(move || {
        scanner::scan_roots(&app, roots, include_node_modules)
    })
    .await
    .map_err(|e| format!("Scan task failed: {}", e))
}

#[tauri::command]
async fn delete_cache_items(
    app: AppHandle,
    targets: Vec<DeleteTarget>,
    use_recycle_bin: bool,
) -> Result<DeleteReport, String> {
    tauri::async_runtime::spawn_blocking(move || {
        scanner::delete_items(&app, targets, use_recycle_bin)
    })
    .await
    .map_err(|e| format!("Delete task failed: {}", e))
}

#[tauri::command]
fn open_in_explorer(path: String) -> Result<(), String> {
    let p = Path::new(&path);
    if !p.exists() {
        return Err("Folder not found on disk.".to_string());
    }
    #[cfg(windows)]
    {
        Command::new("explorer")
            .arg(p)
            .spawn()
            .map_err(|e| format!("Failed to open Explorer: {}", e))?;
    }
    #[cfg(not(windows))]
    {
        let _ = p;
    }
    Ok(())
}

#[tauri::command]
fn open_external_url(app: AppHandle, url: String) -> Result<(), String> {
    app.opener()
        .open_url(url, None::<&str>)
        .map_err(|e| format!("Failed to open URL: {}", e))
}

#[tauri::command]
fn check_path_exists(path: String) -> bool {
    Path::new(&path).is_dir()
}

#[tauri::command]
fn get_app_meta(state: State<'_, AppRuntimeState>) -> AppMeta {
    state.storage.app_meta()
}

#[tauri::command]
async fn check_app_update() -> AppUpdateInfo {
    updater::check_for_app_update().await
}

#[tauri::command]
async fn install_app_update(
    app: AppHandle,
    asset_url: String,
    asset_name: String,
) -> Result<(), String> {
    updater::download_and_apply_update(app, asset_url, asset_name).await
}

fn reveal_main_window(app: &AppHandle) {
    if let Some(win) = app.get_webview_window("main") {
        let state = app.state::<AppRuntimeState>();
        let _ = win.show();
        if state.initial_maximized.swap(false, Ordering::SeqCst) {
            let _ = win.maximize();
        }
        state.window_ready.store(true, Ordering::SeqCst);
        let _ = win.set_focus();
    }
}

#[tauri::command]
fn show_main_window(app: AppHandle) {
    reveal_main_window(&app);
}

#[cfg_attr(mobile, tauri::mobile_entry_point)]
pub fn run() {
    let storage = Arc::new(PortablePaths::init());
    let saved_ws = storage.load_window_state();
    let start_maximized = saved_ws.maximized;

    let runtime_state = AppRuntimeState {
        storage: Arc::clone(&storage),
        window_state: Mutex::new(saved_ws.clone()),
        initial_maximized: AtomicBool::new(start_maximized),
        window_ready: AtomicBool::new(false),
    };

    tauri::Builder::default()
        .plugin(tauri_plugin_dialog::init())
        .plugin(tauri_plugin_opener::init())
        .manage(runtime_state)
        .setup(move |app| {
            let mut builder = WebviewWindowBuilder::new(
                app,
                "main",
                WebviewUrl::App("index.html".into()),
            )
            .title("Build-Cleaner")
            .inner_size(saved_ws.width, saved_ws.height)
            .min_inner_size(900.0, 600.0)
            .decorations(false)
            .visible(false)
            .background_color(Color(250, 250, 250, 255))
            .shadow(true)
            .resizable(true);

            if let (Some(x), Some(y)) = (saved_ws.x, saved_ws.y) {
                builder = builder.position(x as f64, y as f64);
            } else {
                builder = builder.center();
            }

            let main_win = builder.build()?;

            let win_handle = main_win.clone();
            let app_handle = app.handle().clone();
            main_win.on_window_event(move |event| {
                let state = app_handle.state::<AppRuntimeState>();
                match event {
                    WindowEvent::Resized(_) | WindowEvent::Moved(_) => {
                        if !state.window_ready.load(Ordering::SeqCst) {
                            return;
                        }
                        if win_handle.is_minimized().unwrap_or(false) {
                            return;
                        }
                        let is_max = win_handle.is_maximized().unwrap_or(false);
                        if let Ok(mut ws) = state.window_state.lock() {
                            ws.maximized = is_max;
                            if !is_max {
                                let scale = win_handle.scale_factor().unwrap_or(1.0);
                                if let Ok(size) = win_handle.inner_size() {
                                    let logical = size.to_logical::<f64>(scale);
                                    if logical.width >= 900.0 && logical.height >= 600.0 {
                                        ws.width = logical.width;
                                        ws.height = logical.height;
                                    }
                                }
                                if let Ok(pos) = win_handle.outer_position() {
                                    if pos.x > -10000 && pos.y > -10000 {
                                        ws.x = Some(pos.x);
                                        ws.y = Some(pos.y);
                                    }
                                }
                            }
                            state.storage.save_window_state(&ws);
                        }
                    }
                    WindowEvent::CloseRequested { .. } => {
                        let is_max = win_handle.is_maximized().unwrap_or(false);
                        if let Ok(mut ws) = state.window_state.lock() {
                            ws.maximized = is_max;
                            if !is_max && !win_handle.is_minimized().unwrap_or(false) {
                                let scale = win_handle.scale_factor().unwrap_or(1.0);
                                if let Ok(size) = win_handle.inner_size() {
                                    let logical = size.to_logical::<f64>(scale);
                                    if logical.width >= 900.0 && logical.height >= 600.0 {
                                        ws.width = logical.width;
                                        ws.height = logical.height;
                                    }
                                }
                                if let Ok(pos) = win_handle.outer_position() {
                                    if pos.x > -10000 && pos.y > -10000 {
                                        ws.x = Some(pos.x);
                                        ws.y = Some(pos.y);
                                    }
                                }
                            }
                            state.storage.save_window_state(&ws);
                        }
                    }
                    _ => {}
                }
            });

            let failsafe = app.handle().clone();
            std::thread::spawn(move || {
                std::thread::sleep(std::time::Duration::from_millis(1200));
                if let Some(w) = failsafe.get_webview_window("main") {
                    if !w.is_visible().unwrap_or(true) {
                        reveal_main_window(&failsafe);
                    }
                }
            });

            Ok(())
        })
        .invoke_handler(tauri::generate_handler![
            scan_directories,
            delete_cache_items,
            open_in_explorer,
            open_external_url,
            check_path_exists,
            get_app_meta,
            check_app_update,
            install_app_update,
            show_main_window,
        ])
        .run(tauri::generate_context!())
        .expect("error while running Build-Cleaner");
}
