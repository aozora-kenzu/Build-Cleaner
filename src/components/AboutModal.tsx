import { useEffect } from "react";
import {
  X,
  RefreshCw,
  ExternalLink,
  Send,
  Download,
  CheckCircle2,
  AlertCircle,
  Loader2,
} from "lucide-react";
import { Locale, t } from "../i18n/translations";
import { AppMeta, AppUpdateInfo, AppUpdateProgress } from "../types";
import { formatBytes } from "../utils/format";

interface AboutModalProps {
  open: boolean;
  locale: Locale;
  meta: AppMeta | null;
  updateInfo: AppUpdateInfo | null;
  isCheckingUpdate: boolean;
  isInstallingUpdate: boolean;
  updateProgress: AppUpdateProgress | null;
  onCheckUpdate: () => void;
  onInstallUpdate: () => void;
  onOpenUrl: (url: string) => void;
  onOpenFolder: (path: string) => void;
  onClose: () => void;
}

export function AboutModal({
  open,
  locale,
  meta,
  updateInfo,
  isCheckingUpdate,
  isInstallingUpdate,
  updateProgress,
  onCheckUpdate,
  onInstallUpdate,
  onOpenUrl,
  onOpenFolder,
  onClose,
}: AboutModalProps) {
  useEffect(() => {
    if (!open) return;
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === "Escape" && !isInstallingUpdate) {
        onClose();
      }
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [open, isInstallingUpdate, onClose]);

  if (!open) return null;

  const version = meta?.version ?? "1.0.0";
  const githubRepo = meta?.github_repo ?? "https://github.com/aozora-kenzu/Build-Cleaner";
  const telegram = meta?.telegram ?? "https://t.me/AozoraKZ";

  const pct =
    updateProgress?.percent !== null && updateProgress?.percent !== undefined
      ? Math.round(updateProgress.percent)
      : 0;

  const phaseText = updateProgress
    ? updateProgress.phase === "verifying"
      ? t(locale, "about.update.phase.verifying")
      : updateProgress.phase === "installing"
      ? t(locale, "about.update.phase.installing")
      : updateProgress.phase === "restarting"
      ? t(locale, "about.update.phase.restarting")
      : t(locale, "about.update.phase.downloading")
    : "";

  return (
    <div
      className="fixed inset-0 z-40 flex items-center justify-center p-4"
      style={{
        backgroundColor: "rgba(9, 10, 14, 0.58)",
        backdropFilter: "blur(6px)",
      }}
      onClick={() => {
        if (!isInstallingUpdate) onClose();
      }}
    >
      <div
        className="w-full max-w-[660px] max-h-[90vh] flex flex-col rounded-xl border overflow-hidden animate-modal-in"
        style={{
          backgroundColor: "var(--bg-surface)",
          borderColor: "var(--border-strong)",
          boxShadow: "var(--shadow-modal)",
        }}
        onClick={(e) => e.stopPropagation()}
      >
        {/* Header */}
        <div
          className="px-5 py-3.5 border-b flex items-center justify-between shrink-0"
          style={{ borderColor: "var(--border-hairline)" }}
        >
          <span
            className="text-[13px] font-semibold"
            style={{ color: "var(--ink-primary)" }}
          >
            {t(locale, "about.title")}
          </span>
          {!isInstallingUpdate && (
            <button
              type="button"
              onClick={onClose}
              aria-label={t(locale, "about.btn.close")}
              className="w-7 h-7 rounded-md flex items-center justify-center cursor-pointer hover:bg-[var(--bg-subtle)]"
              style={{ color: "var(--ink-muted)" }}
            >
              <X size={15} />
            </button>
          )}
        </div>

        {/* Scrollable Body */}
        <div className="p-5 space-y-3.5 overflow-y-auto">
          {/* App Identity Row */}
          <div className="flex items-center gap-3.5">
            <div
              className="w-11 h-11 rounded-xl flex items-center justify-center shrink-0"
              style={{
                background: "linear-gradient(135deg, #0a56eb 0%, #084ccf 100%)",
                boxShadow: "0 4px 12px rgba(8, 76, 207, 0.3)",
              }}
            >
              <svg width="22" height="22" viewBox="0 0 16 16" fill="none">
                <rect x="2" y="2.5" width="12" height="2" rx="0.5" fill="#FFFFFF" />
                <path d="M11.2 4.5H14L4.8 11.5H2L11.2 4.5Z" fill="#93C5FD" />
                <rect x="2" y="11.5" width="12" height="2" rx="0.5" fill="#FFFFFF" />
              </svg>
            </div>
            <div className="min-w-0">
              <div className="flex items-center gap-2">
                <span
                  className="text-[16px] font-bold tracking-tight"
                  style={{ color: "var(--ink-primary)" }}
                >
                  Build-Cleaner
                </span>
                <span
                  className="text-[11px] font-semibold px-2 py-0.5 rounded border"
                  style={{
                    backgroundColor: "var(--success-soft)",
                    borderColor: "rgba(15, 157, 88, 0.25)",
                    color: "var(--success)",
                  }}
                >
                  v{version}
                </span>
              </div>
              <p className="text-[12px] mt-0.5" style={{ color: "var(--ink-muted)" }}>
                {t(locale, "about.subtitle")}
              </p>
            </div>
          </div>

          {/* Application Update Card */}
          <div
            className="rounded-lg border p-3.5 space-y-3"
            style={{
              backgroundColor: "var(--bg-subtle)",
              borderColor: updateInfo?.update_available
                ? "var(--zed-cobalt)"
                : "var(--border-hairline)",
            }}
          >
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div className="min-w-0 flex-1">
                <div
                  className="text-[12px] font-semibold flex items-center gap-1.5"
                  style={{ color: "var(--ink-primary)" }}
                >
                  {updateInfo?.update_available ? (
                    <>
                      <CheckCircle2 size={14} style={{ color: "var(--zed-cobalt)" }} />
                      {t(locale, "about.update.available_title", {
                        version: updateInfo.latest_version ?? "",
                      })}
                    </>
                  ) : updateInfo?.status === "up_to_date" ? (
                    <>
                      <CheckCircle2 size={14} style={{ color: "var(--success)" }} />
                      {t(locale, "about.update.up_to_date", { version })}
                    </>
                  ) : updateInfo?.status === "error" ||
                    updateInfo?.status === "no_releases" ? (
                    <>
                      <AlertCircle size={14} style={{ color: "var(--warning)" }} />
                      {updateInfo.status === "no_releases"
                        ? t(locale, "about.update.no_releases")
                        : t(locale, "about.update.heading")}
                    </>
                  ) : (
                    t(locale, "about.update.heading")
                  )}
                </div>

                <p className="text-[11px] mt-0.5 truncate" style={{ color: "var(--ink-muted)" }}>
                  {isCheckingUpdate
                    ? t(locale, "about.update.checking")
                    : updateInfo?.message ||
                      t(locale, "about.update.current", { version })}
                </p>
              </div>

              <div className="flex items-center gap-2 shrink-0">
                <button
                  type="button"
                  disabled={isCheckingUpdate || isInstallingUpdate}
                  onClick={onCheckUpdate}
                  className="btn-base btn-secondary h-8 px-3 text-[11px]"
                >
                  <RefreshCw
                    size={13}
                    className={isCheckingUpdate ? "animate-spin" : ""}
                  />
                  {t(locale, "about.update.check_btn")}
                </button>

                {updateInfo?.update_available &&
                  (updateInfo.asset_url ? (
                    <button
                      type="button"
                      disabled={isInstallingUpdate}
                      onClick={onInstallUpdate}
                      className="btn-base btn-primary h-8 px-3.5 text-[11px]"
                    >
                      {isInstallingUpdate ? (
                        <Loader2 size={13} className="animate-spin" />
                      ) : (
                        <Download size={13} />
                      )}
                      {isInstallingUpdate
                        ? t(locale, "about.update.installing")
                        : t(locale, "about.update.btn_install")}
                    </button>
                  ) : (
                    <button
                      type="button"
                      onClick={() => onOpenUrl(updateInfo.release_url)}
                      className="btn-base btn-primary h-8 px-3 text-[11px]"
                    >
                      <ExternalLink size={13} />
                      {t(locale, "about.update.btn_open_release")}
                    </button>
                  ))}
              </div>
            </div>

            {updateInfo?.update_available && updateInfo.release_notes && !isInstallingUpdate && (
              <div
                className="rounded-md border p-2.5 text-[11px] max-h-24 overflow-y-auto whitespace-pre-wrap leading-relaxed"
                style={{
                  backgroundColor: "var(--bg-surface)",
                  borderColor: "var(--border-hairline)",
                  color: "var(--ink-secondary)",
                }}
              >
                {updateInfo.release_notes}
              </div>
            )}

            {isInstallingUpdate && updateProgress && (
              <div className="space-y-1.5">
                <div className="flex items-center justify-between text-[11px]">
                  <span style={{ color: "var(--ink-primary)" }}>{phaseText}</span>
                  <span style={{ color: "var(--zed-cobalt)" }}>
                    {pct}%
                    {updateProgress.total_bytes
                      ? ` (${formatBytes(updateProgress.downloaded_bytes)} / ${formatBytes(
                          updateProgress.total_bytes
                        )})`
                      : ""}
                  </span>
                </div>
                <div
                  className="h-2 rounded-full overflow-hidden"
                  style={{ backgroundColor: "var(--bg-surface)" }}
                >
                  <div
                    className="h-full rounded-full transition-all duration-200"
                    style={{
                      width: `${pct}%`,
                      backgroundColor: "var(--zed-cobalt)",
                    }}
                  />
                </div>
              </div>
            )}
          </div>

          {/* Description Card */}
          <div
            className="rounded-lg border p-3.5 text-[11.5px] leading-relaxed"
            style={{
              backgroundColor: "var(--bg-subtle)",
              borderColor: "var(--border-hairline)",
              color: "var(--ink-secondary)",
            }}
          >
            {t(locale, "about.desc")}
          </div>

          {/* Metadata Table */}
          <div
            className="rounded-lg border p-3.5 space-y-2 text-[11.5px]"
            style={{
              backgroundColor: "var(--bg-subtle)",
              borderColor: "var(--border-hairline)",
            }}
          >
            <MetaRow
              label={t(locale, "about.meta.version")}
              value={`v${version}`}
              accentColor="var(--success)"
            />
            <MetaRow
              label={t(locale, "about.meta.developer")}
              value={meta?.developer ?? "AKZ Team"}
            />
            <MetaLinkRow
              label={t(locale, "about.meta.email")}
              value={meta?.email ?? "aozora@botsec.dev"}
              onClick={() => onOpenUrl(`mailto:${meta?.email ?? "aozora@botsec.dev"}`)}
            />
            <MetaLinkRow
              label={t(locale, "about.meta.website")}
              value={meta?.website ?? "https://botsec.dev"}
              onClick={() => onOpenUrl(meta?.website ?? "https://botsec.dev")}
            />
            <MetaLinkRow
              label={t(locale, "about.meta.telegram")}
              value={telegram}
              onClick={() => onOpenUrl(telegram)}
            />
            <MetaLinkRow
              label={t(locale, "about.meta.github")}
              value={githubRepo}
              onClick={() => onOpenUrl(githubRepo)}
            />
            <MetaRow
              label={t(locale, "about.meta.license")}
              value={meta?.license ?? "MIT License (Copyright © 2026 AKZ Team)"}
            />
            <MetaRow
              label={t(locale, "about.meta.built_with")}
              value={meta?.built_with ?? "Rust + Tauri v2 + React + TypeScript"}
            />
            {meta?.app_dir && (
              <MetaLinkRow
                label={t(locale, "about.meta.app_folder")}
                value={meta.app_dir}
                onClick={() => onOpenFolder(meta.app_dir)}
              />
            )}
            {meta?.data_dir && (
              <MetaLinkRow
                label={t(locale, "about.meta.data_folder")}
                value={meta.data_dir}
                onClick={() => onOpenFolder(meta.data_dir)}
              />
            )}
          </div>
        </div>

        {/* Footer */}
        <div
          className="px-5 py-3 border-t flex items-center justify-between gap-2 shrink-0"
          style={{
            backgroundColor: "var(--bg-subtle)",
            borderColor: "var(--border-hairline)",
          }}
        >
          <div className="flex items-center gap-2">
            <button
              type="button"
              onClick={() => onOpenUrl(githubRepo)}
              className="btn-base btn-secondary h-8 px-3 text-[11px]"
            >
              <ExternalLink size={13} />
              {t(locale, "about.btn.github")}
            </button>
            <button
              type="button"
              onClick={() => onOpenUrl(telegram)}
              className="btn-base btn-secondary h-8 px-3 text-[11px]"
            >
              <Send size={13} />
              {t(locale, "about.btn.telegram")}
            </button>
          </div>

          <button
            type="button"
            disabled={isInstallingUpdate}
            onClick={onClose}
            className="btn-base btn-primary h-8 px-4 text-[12px]"
          >
            {t(locale, "about.btn.close")}
          </button>
        </div>
      </div>
    </div>
  );
}

function MetaRow({
  label,
  value,
  accentColor,
}: {
  label: string;
  value: string;
  accentColor?: string;
}) {
  return (
    <div className="grid grid-cols-[124px_1fr] gap-3 items-baseline">
      <span style={{ color: "var(--ink-muted)" }}>{label}</span>
      <span
        className="font-medium break-all"
        style={{ color: accentColor ?? "var(--ink-primary)" }}
      >
        {value}
      </span>
    </div>
  );
}

function MetaLinkRow({
  label,
  value,
  onClick,
}: {
  label: string;
  value: string;
  onClick: () => void;
}) {
  return (
    <div className="grid grid-cols-[124px_1fr] gap-3 items-baseline">
      <span style={{ color: "var(--ink-muted)" }}>{label}</span>
      <button
        type="button"
        onClick={onClick}
        className="text-left underline underline-offset-2 break-all cursor-pointer transition-opacity hover:opacity-80"
        style={{ color: "var(--zed-cobalt)" }}
      >
        {value}
      </button>
    </div>
  );
}
