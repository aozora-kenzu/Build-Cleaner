import { useEffect } from "react";
import { Trash2, Flame, ShieldCheck, AlertTriangle, X, Loader2 } from "lucide-react";
import { Locale, t } from "../i18n/translations";
import { CacheItem, DeleteProgress } from "../types";
import { formatBytes, formatNumber } from "../utils/format";

interface ConfirmCleanModalProps {
  open: boolean;
  locale: Locale;
  items: CacheItem[];
  useRecycleBin: boolean;
  onChangeMode: (recycle: boolean) => void;
  isDeleting: boolean;
  progress: DeleteProgress | null;
  onClose: () => void;
  onConfirm: () => void;
}

export function ConfirmCleanModal({
  open,
  locale,
  items,
  useRecycleBin,
  onChangeMode,
  isDeleting,
  progress,
  onClose,
  onConfirm,
}: ConfirmCleanModalProps) {
  useEffect(() => {
    if (!open) return;
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === "Escape" && !isDeleting) {
        onClose();
      }
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, [open, isDeleting, onClose]);

  if (!open) return null;

  const totalBytes = items.reduce((acc, item) => acc + item.size_bytes, 0);
  const totalFiles = items.reduce((acc, item) => acc + item.file_count, 0);
  const hasNodeModules = items.some((i) => i.category === "node_modules");
  const pct =
    progress && progress.total > 0
      ? Math.min(100, Math.round((progress.completed / progress.total) * 100))
      : 0;

  return (
    <div
      className="fixed inset-0 z-40 flex items-center justify-center p-4"
      style={{
        backgroundColor: "rgba(9, 10, 14, 0.56)",
        backdropFilter: "blur(6px)",
      }}
      onClick={() => {
        if (!isDeleting) onClose();
      }}
    >
      <div
        className="w-full max-w-[540px] rounded-xl border overflow-hidden animate-modal-in"
        style={{
          backgroundColor: "var(--bg-surface)",
          borderColor: "var(--border-strong)",
          boxShadow: "var(--shadow-modal)",
        }}
        onClick={(e) => e.stopPropagation()}
      >
        {/* Header */}
        <div
          className="px-5 py-4 border-b flex items-center justify-between"
          style={{ borderColor: "var(--border-hairline)" }}
        >
          <div className="flex items-center gap-2.5">
            <div
              className="w-8 h-8 rounded-lg flex items-center justify-center"
              style={{
                backgroundColor: useRecycleBin
                  ? "var(--zed-cobalt-soft)"
                  : "var(--danger-soft)",
                color: useRecycleBin ? "var(--zed-cobalt)" : "var(--danger)",
              }}
            >
              {useRecycleBin ? <Trash2 size={16} /> : <Flame size={16} />}
            </div>
            <div>
              <h2
                className="text-[14px] font-semibold"
                style={{ color: "var(--ink-primary)" }}
              >
                {t(locale, "confirm.title")}
              </h2>
              <p className="text-[11px]" style={{ color: "var(--ink-muted)" }}>
                {t(locale, "confirm.subtitle")}
              </p>
            </div>
          </div>

          {!isDeleting && (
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

        {/* Body */}
        <div className="p-5 space-y-4">
          {/* Summary Box */}
          <div
            className="grid grid-cols-3 rounded-lg border overflow-hidden"
            style={{
              backgroundColor: "var(--bg-subtle)",
              borderColor: "var(--border-hairline)",
            }}
          >
            <div className="p-3 border-r" style={{ borderColor: "var(--border-hairline)" }}>
              <div className="text-[10px] uppercase tracking-wider" style={{ color: "var(--ink-muted)" }}>
                {t(locale, "confirm.folders")}
              </div>
              <div className="text-[16px] font-semibold mt-0.5" style={{ color: "var(--ink-primary)" }}>
                {items.length}
              </div>
            </div>
            <div className="p-3 border-r" style={{ borderColor: "var(--border-hairline)" }}>
              <div className="text-[10px] uppercase tracking-wider" style={{ color: "var(--ink-muted)" }}>
                {t(locale, "confirm.files")}
              </div>
              <div className="text-[16px] font-semibold mt-0.5" style={{ color: "var(--ink-primary)" }}>
                {formatNumber(totalFiles, locale)}
              </div>
            </div>
            <div className="p-3">
              <div className="text-[10px] uppercase tracking-wider" style={{ color: "var(--ink-muted)" }}>
                {t(locale, "confirm.estimated")}
              </div>
              <div className="text-[16px] font-bold mt-0.5" style={{ color: "var(--zed-cobalt)" }}>
                {formatBytes(totalBytes)}
              </div>
            </div>
          </div>

          {/* Deletion Mode Cards */}
          <div className="space-y-2">
            <div className="text-[11px] font-medium" style={{ color: "var(--ink-secondary)" }}>
              {t(locale, "confirm.mode_label")}
            </div>
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
              <button
                type="button"
                disabled={isDeleting}
                onClick={() => onChangeMode(true)}
                className="text-left p-3 rounded-lg border transition-all cursor-pointer disabled:opacity-60"
                style={{
                  backgroundColor: useRecycleBin
                    ? "var(--bg-selected)"
                    : "var(--bg-surface)",
                  borderColor: useRecycleBin
                    ? "var(--zed-cobalt)"
                    : "var(--border-hairline)",
                  boxShadow: useRecycleBin
                    ? "0 0 0 2px var(--zed-cobalt-soft)"
                    : "none",
                }}
              >
                <div className="flex items-center justify-between">
                  <span
                    className="text-[12px] font-semibold flex items-center gap-1.5"
                    style={{ color: "var(--ink-primary)" }}
                  >
                    <ShieldCheck size={14} style={{ color: "var(--zed-cobalt)" }} />
                    {t(locale, "confirm.recycle.title")}
                  </span>
                  <span
                    className="text-[10px] px-1.5 py-0.5 rounded font-medium"
                    style={{
                      backgroundColor: "var(--zed-cobalt-soft)",
                      color: "var(--zed-cobalt)",
                    }}
                  >
                    {t(locale, "confirm.recycle.badge")}
                  </span>
                </div>
                <p className="text-[11px] mt-1 leading-relaxed" style={{ color: "var(--ink-muted)" }}>
                  {t(locale, "confirm.recycle.desc")}
                </p>
              </button>

              <button
                type="button"
                disabled={isDeleting}
                onClick={() => onChangeMode(false)}
                className="text-left p-3 rounded-lg border transition-all cursor-pointer disabled:opacity-60"
                style={{
                  backgroundColor: !useRecycleBin
                    ? "var(--danger-soft)"
                    : "var(--bg-surface)",
                  borderColor: !useRecycleBin
                    ? "var(--danger)"
                    : "var(--border-hairline)",
                  boxShadow: !useRecycleBin
                    ? "0 0 0 2px rgba(220, 38, 38, 0.14)"
                    : "none",
                }}
              >
                <div className="flex items-center justify-between">
                  <span
                    className="text-[12px] font-semibold flex items-center gap-1.5"
                    style={{ color: "var(--ink-primary)" }}
                  >
                    <Flame size={14} style={{ color: "var(--danger)" }} />
                    {t(locale, "confirm.permanent.title")}
                  </span>
                  <span
                    className="text-[10px] px-1.5 py-0.5 rounded font-medium"
                    style={{
                      backgroundColor: "var(--danger-soft)",
                      color: "var(--danger)",
                    }}
                  >
                    {t(locale, "confirm.permanent.badge")}
                  </span>
                </div>
                <p className="text-[11px] mt-1 leading-relaxed" style={{ color: "var(--ink-muted)" }}>
                  {t(locale, "confirm.permanent.desc")}
                </p>
              </button>
            </div>
          </div>

          {hasNodeModules && (
            <div
              className="flex items-start gap-2 p-2.5 rounded-lg border text-[11px]"
              style={{
                backgroundColor: "var(--warning-soft)",
                borderColor: "rgba(217, 119, 6, 0.25)",
                color: "var(--warning)",
              }}
            >
              <AlertTriangle size={14} className="shrink-0 mt-0.5" />
              <span>{t(locale, "confirm.nm_warning")}</span>
            </div>
          )}

          {/* Preview List */}
          <div
            className="rounded-lg border p-2.5 space-y-1.5"
            style={{
              backgroundColor: "var(--bg-subtle)",
              borderColor: "var(--border-hairline)",
            }}
          >
            {items.slice(0, 4).map((item) => (
              <div
                key={item.id}
                className="flex items-center justify-between gap-3 text-[11px]"
              >
                <span className="truncate" style={{ color: "var(--ink-secondary)" }}>
                  {item.rel_path}
                </span>
                <span className="shrink-0 font-semibold" style={{ color: "var(--ink-primary)" }}>
                  {formatBytes(item.size_bytes)}
                </span>
              </div>
            ))}
            {items.length > 4 && (
              <div className="text-[10px] pt-0.5" style={{ color: "var(--ink-muted)" }}>
                {t(locale, "confirm.more_items", { count: items.length - 4 })}
              </div>
            )}
          </div>

          {/* Live Deletion Progress */}
          {isDeleting && (
            <div className="space-y-1.5 pt-1">
              <div className="flex items-center justify-between text-[11px]">
                <span className="flex items-center gap-1.5 font-medium" style={{ color: "var(--ink-primary)" }}>
                  <Loader2 size={13} className="animate-spin" style={{ color: "var(--zed-cobalt)" }} />
                  {t(locale, "confirm.cleaning", {
                    done: progress?.completed ?? 0,
                    total: progress?.total ?? items.length,
                  })}
                </span>
                <span style={{ color: "var(--zed-cobalt)" }}>{pct}%</span>
              </div>
              <div
                className="h-2 rounded-full overflow-hidden"
                style={{ backgroundColor: "var(--bg-subtle)" }}
              >
                <div
                  className="h-full transition-all duration-200 rounded-full"
                  style={{
                    width: `${pct}%`,
                    backgroundColor: useRecycleBin ? "var(--zed-cobalt)" : "var(--danger)",
                  }}
                />
              </div>
              {progress?.current_path && (
                <p className="text-[10px] truncate" style={{ color: "var(--ink-muted)" }}>
                  {progress.current_path}
                </p>
              )}
            </div>
          )}
        </div>

        {/* Footer */}
        <div
          className="px-5 py-3.5 border-t flex items-center justify-end gap-2.5"
          style={{
            backgroundColor: "var(--bg-subtle)",
            borderColor: "var(--border-hairline)",
          }}
        >
          <button
            type="button"
            disabled={isDeleting}
            onClick={onClose}
            className="btn-base btn-secondary h-8 px-3.5 text-[12px]"
          >
            {t(locale, "confirm.cancel")}
          </button>

          <button
            type="button"
            disabled={isDeleting}
            onClick={onConfirm}
            className={`btn-base h-8 px-4 text-[12px] ${
              useRecycleBin ? "btn-primary" : "btn-danger"
            }`}
          >
            {isDeleting ? (
              <>
                <Loader2 size={14} className="animate-spin" />
                {t(locale, "confirm.processing")}
              </>
            ) : useRecycleBin ? (
              <>
                <Trash2 size={14} />
                {t(locale, "confirm.btn_recycle")}
              </>
            ) : (
              <>
                <Flame size={14} />
                {t(locale, "confirm.btn_permanent", {
                  size: formatBytes(totalBytes),
                })}
              </>
            )}
          </button>
        </div>
      </div>
    </div>
  );
}
