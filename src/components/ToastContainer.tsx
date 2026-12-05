import { CheckCircle2, AlertTriangle, Info, XCircle, X } from "lucide-react";
import { ToastItem } from "../types";

interface ToastContainerProps {
  toasts: ToastItem[];
  onDismiss: (id: string) => void;
}

const VARIANT_STYLES = {
  success: {
    icon: CheckCircle2,
    accent: "var(--success)",
    soft: "var(--success-soft)",
  },
  error: {
    icon: XCircle,
    accent: "var(--danger)",
    soft: "var(--danger-soft)",
  },
  warning: {
    icon: AlertTriangle,
    accent: "var(--warning)",
    soft: "var(--warning-soft)",
  },
  info: {
    icon: Info,
    accent: "var(--zed-cobalt)",
    soft: "var(--zed-cobalt-soft)",
  },
};

export function ToastContainer({ toasts, onDismiss }: ToastContainerProps) {
  if (toasts.length === 0) return null;

  return (
    <div
      className="fixed bottom-4 right-4 z-50 flex flex-col gap-2.5 w-[350px] max-w-[calc(100vw-2rem)] pointer-events-none"
      aria-live="polite"
    >
      {toasts.map((toast) => {
        const cfg = VARIANT_STYLES[toast.variant];
        const Icon = cfg.icon;

        return (
          <div
            key={toast.id}
            className="pointer-events-auto relative overflow-hidden rounded-lg border p-3 animate-toast-in"
            style={{
              backgroundColor: "var(--bg-surface)",
              borderColor: "var(--border-strong)",
              boxShadow: "var(--shadow-modal)",
            }}
          >
            <div className="flex items-start gap-2.5">
              <div
                className="w-7 h-7 rounded-md flex items-center justify-center shrink-0 mt-0.5"
                style={{
                  backgroundColor: cfg.soft,
                  color: cfg.accent,
                }}
              >
                <Icon size={15} />
              </div>

              <div className="flex-1 min-w-0">
                <p
                  className="text-[12px] font-semibold leading-snug"
                  style={{ color: "var(--ink-primary)" }}
                >
                  {toast.title}
                </p>
                {toast.description && (
                  <p
                    className="text-[11px] mt-0.5 leading-relaxed break-words"
                    style={{ color: "var(--ink-secondary)" }}
                  >
                    {toast.description}
                  </p>
                )}

                {toast.actionLabel && toast.onAction && (
                  <button
                    type="button"
                    onClick={() => {
                      toast.onAction?.();
                      onDismiss(toast.id);
                    }}
                    className="btn-base btn-secondary mt-2 h-6 px-2 text-[11px]"
                  >
                    {toast.actionLabel}
                  </button>
                )}
              </div>

              <button
                type="button"
                onClick={() => onDismiss(toast.id)}
                aria-label="Close"
                className="w-6 h-6 rounded flex items-center justify-center shrink-0 cursor-pointer transition-colors hover:bg-[var(--bg-subtle)]"
                style={{ color: "var(--ink-muted)" }}
              >
                <X size={13} />
              </button>
            </div>

            <div
              className="absolute bottom-0 left-0 right-0 h-[2px] origin-left"
              style={{
                backgroundColor: cfg.accent,
                animation: `toastShrink ${toast.durationMs}ms linear forwards`,
              }}
            />
          </div>
        );
      })}
    </div>
  );
}
