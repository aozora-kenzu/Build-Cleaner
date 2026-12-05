import { useEffect, useState } from "react";
import { getCurrentWindow } from "@tauri-apps/api/window";
import {
  Minus,
  Square,
  Copy,
  X,
  Sun,
  Moon,
  Sparkles,
  Info,
  Globe,
} from "lucide-react";
import { LOCALE_OPTIONS, Locale, t } from "../i18n/translations";

interface TitleBarProps {
  theme: "light" | "dark";
  onToggleTheme: () => void;
  locale: Locale;
  onChangeLocale: (locale: Locale) => void;
  isScanning: boolean;
  isDeleting: boolean;
  statusText: string;
  updateAvailable: boolean;
  onOpenAbout: () => void;
}

export function TitleBar({
  theme,
  onToggleTheme,
  locale,
  onChangeLocale,
  isScanning,
  isDeleting,
  statusText,
  updateAvailable,
  onOpenAbout,
}: TitleBarProps) {
  const [isMaximized, setIsMaximized] = useState(false);

  useEffect(() => {
    const win = getCurrentWindow();
    let unlisten: (() => void) | undefined;

    const syncMax = () => {
      win.isMaximized().then(setIsMaximized).catch(() => {});
    };

    syncMax();
    const timer = window.setTimeout(syncMax, 180);

    win
      .onResized(() => {
        syncMax();
      })
      .then((fn) => {
        unlisten = fn;
      })
      .catch(() => {});

    return () => {
      window.clearTimeout(timer);
      if (unlisten) unlisten();
    };
  }, []);

  const handleMinimize = () => {
    getCurrentWindow().minimize().catch(() => {});
  };

  const handleToggleMaximize = () => {
    getCurrentWindow().toggleMaximize().catch(() => {});
  };

  const handleClose = () => {
    getCurrentWindow().close().catch(() => {});
  };

  const busy = isScanning || isDeleting;

  return (
    <header
      className="h-11 shrink-0 flex items-center justify-between px-3 border-b select-none zed-dot-grid"
      style={{
        backgroundColor: "var(--bg-surface)",
        borderColor: "var(--border-hairline)",
      }}
    >
      {/* Left: Brand & Drag Region */}
      <div
        data-tauri-drag-region
        onDoubleClick={handleToggleMaximize}
        className="flex items-center gap-2.5 flex-1 h-full min-w-0 pr-3"
      >
        <div
          data-tauri-drag-region
          className="w-6 h-6 rounded-md flex items-center justify-center shrink-0"
          style={{
            background: "linear-gradient(135deg, #0a56eb 0%, #084ccf 100%)",
            boxShadow: "0 2px 6px rgba(8, 76, 207, 0.3)",
          }}
        >
          <svg
            width="14"
            height="14"
            viewBox="0 0 16 16"
            fill="none"
            className="pointer-events-none"
          >
            <rect x="2" y="2.5" width="12" height="2" rx="0.5" fill="#FFFFFF" />
            <path d="M11.2 4.5H14L4.8 11.5H2L11.2 4.5Z" fill="#93C5FD" />
            <rect x="2" y="11.5" width="12" height="2" rx="0.5" fill="#FFFFFF" />
          </svg>
        </div>

        <div data-tauri-drag-region className="flex items-center gap-2 min-w-0">
          <span
            data-tauri-drag-region
            className="text-[13px] font-semibold tracking-tight truncate"
            style={{ color: "var(--ink-primary)" }}
          >
            Build-Cleaner
          </span>
          <span
            data-tauri-drag-region
            className="text-[10px] font-medium px-1.5 py-0.5 rounded border"
            style={{
              backgroundColor: "var(--bg-subtle)",
              borderColor: "var(--border-hairline)",
              color: "var(--ink-muted)",
            }}
          >
            v1.0.0
          </span>
        </div>

        <div
          data-tauri-drag-region
          className="hidden sm:flex items-center gap-1.5 ml-2 px-2 py-0.5 rounded-full text-[11px] border max-w-[340px]"
          style={{
            backgroundColor: busy ? "var(--zed-cobalt-soft)" : "var(--bg-subtle)",
            borderColor: busy ? "var(--zed-cobalt-ring)" : "var(--border-hairline)",
            color: busy ? "var(--zed-cobalt)" : "var(--ink-secondary)",
          }}
        >
          <span
            className={`w-1.5 h-1.5 rounded-full shrink-0 ${busy ? "animate-pulse" : ""}`}
            style={{
              backgroundColor: busy ? "var(--zed-cobalt)" : "var(--success)",
            }}
          />
          <span data-tauri-drag-region className="truncate">
            {statusText}
          </span>
        </div>
      </div>

      {/* Right: Language, Theme, About & Window Controls */}
      <div className="flex items-center gap-1 shrink-0">
        {/* Language Switcher */}
        <div
          className="flex items-center gap-1 h-7 px-2 rounded-md border text-[11px]"
          title={t(locale, "title.language")}
          style={{
            backgroundColor: "var(--bg-subtle)",
            borderColor: "var(--border-hairline)",
            color: "var(--ink-secondary)",
          }}
        >
          <Globe size={12} style={{ color: "var(--ink-muted)" }} />
          <select
            value={locale}
            onChange={(e) => onChangeLocale(e.target.value as Locale)}
            aria-label={t(locale, "title.language")}
            className="bg-transparent outline-none cursor-pointer text-[11px] font-medium"
            style={{ color: "var(--ink-primary)" }}
          >
            {LOCALE_OPTIONS.map((opt) => (
              <option
                key={opt.code}
                value={opt.code}
                style={{ backgroundColor: "var(--bg-surface)" }}
              >
                {opt.short} · {opt.label}
              </option>
            ))}
          </select>
        </div>

        {/* Theme Toggle */}
        <button
          type="button"
          onClick={onToggleTheme}
          title={
            theme === "light"
              ? t(locale, "title.theme.to_dark")
              : t(locale, "title.theme.to_light")
          }
          className="btn-base btn-ghost h-7 px-2 text-[11px]"
        >
          {theme === "light" ? <Moon size={13} /> : <Sun size={13} />}
          <span className="hidden md:inline">
            {theme === "light"
              ? t(locale, "title.theme.dark")
              : t(locale, "title.theme.light")}
          </span>
        </button>

        {/* About & Update */}
        <button
          type="button"
          onClick={onOpenAbout}
          title={
            updateAvailable
              ? t(locale, "title.about_update_tooltip")
              : t(locale, "title.about")
          }
          className="btn-base btn-ghost h-7 px-2 text-[11px] relative"
        >
          <Info size={13} />
          <span className="hidden md:inline">{t(locale, "title.about")}</span>
          {updateAvailable && (
            <span
              className="w-2 h-2 rounded-full animate-pulse"
              style={{ backgroundColor: "var(--zed-cobalt)" }}
            />
          )}
        </button>

        <div
          className="h-4 w-px mx-1"
          style={{ backgroundColor: "var(--border-hairline)" }}
        />

        <span
          className="hidden xl:inline-flex items-center gap-1 text-[10px] px-1.5 py-0.5 rounded mr-1"
          style={{ color: "var(--ink-muted)" }}
        >
          <Sparkles size={11} style={{ color: "var(--zed-cobalt)" }} />
          {t(locale, "title.portable")}
        </span>

        <button
          type="button"
          onClick={handleMinimize}
          aria-label="Minimize"
          className="w-8 h-7 rounded-md flex items-center justify-center transition-colors duration-150 cursor-pointer hover:bg-[var(--bg-subtle)]"
          style={{ color: "var(--ink-secondary)" }}
        >
          <Minus size={14} />
        </button>

        <button
          type="button"
          onClick={handleToggleMaximize}
          aria-label={isMaximized ? "Restore" : "Maximize"}
          className="w-8 h-7 rounded-md flex items-center justify-center transition-colors duration-150 cursor-pointer hover:bg-[var(--bg-subtle)]"
          style={{ color: "var(--ink-secondary)" }}
        >
          {isMaximized ? <Copy size={12} /> : <Square size={12} />}
        </button>

        <button
          type="button"
          onClick={handleClose}
          aria-label="Close"
          className="w-8 h-7 rounded-md flex items-center justify-center transition-colors duration-150 cursor-pointer hover:bg-[#dc2626] hover:text-white"
          style={{ color: "var(--ink-secondary)" }}
        >
          <X size={14} />
        </button>
      </div>
    </header>
  );
}
