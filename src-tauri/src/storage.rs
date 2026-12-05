use serde::{Deserialize, Serialize};
use std::fs;
use std::path::{Path, PathBuf};

#[derive(Debug, Clone)]
pub struct PortablePaths {
    pub app_dir: PathBuf,
    pub data_dir: PathBuf,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct WindowState {
    pub width: f64,
    pub height: f64,
    pub x: Option<i32>,
    pub y: Option<i32>,
    pub maximized: bool,
}

impl Default for WindowState {
    fn default() -> Self {
        Self {
            width: 1180.0,
            height: 760.0,
            x: None,
            y: None,
            maximized: false,
        }
    }
}

#[derive(Debug, Clone, Serialize)]
pub struct AppMeta {
    pub version: String,
    pub developer: String,
    pub email: String,
    pub website: String,
    pub telegram: String,
    pub github_repo: String,
    pub license: String,
    pub built_with: String,
    pub app_dir: String,
    pub data_dir: String,
}

fn dir_is_writable(dir: &Path) -> bool {
    if fs::create_dir_all(dir).is_err() {
        return false;
    }
    let probe = dir.join(".write_probe");
    if fs::write(&probe, b"ok").is_ok() {
        let _ = fs::remove_file(&probe);
        true
    } else {
        false
    }
}

impl PortablePaths {
    pub fn init() -> Self {
        let app_dir = std::env::current_exe()
            .ok()
            .and_then(|exe| exe.parent().map(|p| p.to_path_buf()))
            .unwrap_or_else(|| std::env::current_dir().unwrap_or_else(|_| PathBuf::from(".")));

        let local_data = app_dir.join("data");
        let data_dir = if dir_is_writable(&local_data) {
            local_data
        } else {
            let fallback = std::env::var_os("LOCALAPPDATA")
                .map(PathBuf::from)
                .unwrap_or_else(std::env::temp_dir)
                .join("Build-Cleaner")
                .join("data");
            let _ = fs::create_dir_all(&fallback);
            fallback
        };

        Self { app_dir, data_dir }
    }

    pub fn window_state_path(&self) -> PathBuf {
        self.data_dir.join("window-state.json")
    }

    pub fn load_window_state(&self) -> WindowState {
        let path = self.window_state_path();
        let Ok(raw) = fs::read_to_string(&path) else {
            return WindowState::default();
        };
        let Ok(mut state) = serde_json::from_str::<WindowState>(&raw) else {
            return WindowState::default();
        };
        if !state.width.is_finite() || state.width < 900.0 {
            state.width = 1180.0;
        }
        if !state.height.is_finite() || state.height < 600.0 {
            state.height = 760.0;
        }
        if let (Some(x), Some(y)) = (state.x, state.y) {
            if x < -10000 || y < -10000 {
                state.x = None;
                state.y = None;
            }
        }
        state
    }

    pub fn save_window_state(&self, state: &WindowState) {
        let _ = fs::create_dir_all(&self.data_dir);
        if let Ok(json) = serde_json::to_string_pretty(state) {
            let _ = fs::write(self.window_state_path(), json);
        }
    }

    pub fn app_meta(&self) -> AppMeta {
        AppMeta {
            version: env!("CARGO_PKG_VERSION").to_string(),
            developer: "AKZ Team".to_string(),
            email: "aozora@botsec.dev".to_string(),
            website: "https://botsec.dev".to_string(),
            telegram: "https://t.me/AozoraKZ".to_string(),
            github_repo: "https://github.com/aozora-kenzu/Build-Cleaner".to_string(),
            license: "MIT License (Copyright © 2026 AKZ Team)".to_string(),
            built_with: "Rust + Tauri v2 + React + TypeScript".to_string(),
            app_dir: self.app_dir.to_string_lossy().to_string(),
            data_dir: self.data_dir.to_string_lossy().to_string(),
        }
    }
}
