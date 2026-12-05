import { Locale, t } from "../i18n/translations";

export function formatBytes(bytes: number): string {
  if (bytes <= 0) return "0 B";
  const units = ["B", "KB", "MB", "GB", "TB"];
  const idx = Math.min(Math.floor(Math.log(bytes) / Math.log(1024)), units.length - 1);
  const value = bytes / Math.pow(1024, idx);
  if (idx === 0) return `${bytes} B`;
  if (idx === 1) return `${value.toFixed(0)} KB`;
  if (idx === 2) return `${value.toFixed(1)} MB`;
  return `${value.toFixed(2)} GB`;
}

export function formatNumber(n: number, locale: Locale = "en"): string {
  const bcp =
    locale === "id"
      ? "id-ID"
      : locale === "ja"
      ? "ja-JP"
      : locale === "zh"
      ? "zh-CN"
      : "en-US";
  return new Intl.NumberFormat(bcp).format(n);
}

export function formatDuration(ms: number, locale: Locale = "en"): string {
  if (ms < 1000) return t(locale, "dur.ms", { n: ms });
  const sec = ms / 1000;
  if (sec < 60) return t(locale, "dur.sec", { n: sec.toFixed(2) });
  const min = Math.floor(sec / 60);
  const rem = Math.round(sec % 60);
  return t(locale, "dur.min_sec", { m: min, s: rem });
}

export function formatRelativeTime(epochMs: number, locale: Locale = "en"): string {
  if (!epochMs) return "-";
  const diffSec = Math.max(0, Math.floor((Date.now() - epochMs) / 1000));
  if (diffSec < 60) return t(locale, "time.just_now");
  const diffMin = Math.floor(diffSec / 60);
  if (diffMin < 60) return t(locale, "time.min_ago", { n: diffMin });
  const diffHour = Math.floor(diffMin / 60);
  if (diffHour < 24) return t(locale, "time.hour_ago", { n: diffHour });
  const diffDay = Math.floor(diffHour / 24);
  if (diffDay < 30) return t(locale, "time.day_ago", { n: diffDay });
  const diffMonth = Math.floor(diffDay / 30);
  if (diffMonth < 12) return t(locale, "time.month_ago", { n: diffMonth });
  const diffYear = Math.floor(diffMonth / 12);
  return t(locale, "time.year_ago", { n: diffYear });
}
