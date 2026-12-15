using System.Globalization;
using BuildCleaner.Core.Models;

namespace BuildCleaner.Core.Formatting;

public static class FormatHelper
{
    private static readonly string[] ByteUnits = ["B", "KB", "MB", "GB", "TB"];

    public static string FormatBytes(long bytes)
    {
        if (bytes <= 0)
        {
            return "0 B";
        }

        double val = bytes;
        int idx = Math.Min((int)Math.Floor(Math.Log(val) / Math.Log(1024.0)), ByteUnits.Length - 1);
        double scaled = val / Math.Pow(1024.0, idx);

        if (idx == 0)
        {
            return $"{bytes} B";
        }

        if (idx == 1)
        {
            return $"{scaled:0} KB";
        }

        if (idx == 2)
        {
            return $"{scaled:0.0} MB";
        }

        return $"{scaled:0.00} {ByteUnits[idx]}";
    }

    public static string FormatDuration(long ms)
    {
        if (ms < 1000)
        {
            return $"{ms} ms";
        }

        double sec = ms / 1000.0;
        if (sec < 60)
        {
            return $"{sec:0.00} s";
        }

        int min = (int)(sec / 60);
        int rem = (int)Math.Round(sec % 60);
        return $"{min}m {rem}s";
    }

    public static string FormatRelativeTime(long epochMs, long nowEpochMs)
    {
        if (epochMs <= 0)
        {
            return "-";
        }

        long diffSec = Math.Max(0, (nowEpochMs - epochMs) / 1000);
        if (diffSec < 60)
        {
            return "just now";
        }

        long diffMin = diffSec / 60;
        if (diffMin < 60)
        {
            return $"{diffMin}m ago";
        }

        long diffHours = diffMin / 60;
        if (diffHours < 24)
        {
            return $"{diffHours}h ago";
        }

        long diffDays = diffHours / 24;
        return $"{diffDays}d ago";
    }

    public static string CategoryLabel(CacheCategory category) => category switch
    {
        CacheCategory.RustTauri => "Rust / Tauri",
        CacheCategory.DotNet => ".NET (bin/obj)",
        CacheCategory.DotNetArtifacts => ".NET Artifacts",
        CacheCategory.JsCache => "JS Cache",
        CacheCategory.PythonCache => "Python Cache",
        CacheCategory.NodeModules => "node_modules",
        _ => category.ToString()
    };

    public static string FormatCount(long count) =>
        count.ToString("N0", CultureInfo.InvariantCulture);
}
