using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using BuildCleaner.Core.Models;
using Microsoft.VisualBasic.FileIO;

namespace BuildCleaner.Core.Scanning;

public sealed class AllowedDeleteTarget
{
    public required string Root { get; init; }
    public required string FullPath { get; init; }
    public required CacheCategory Category { get; init; }
    public required long SizeBytes { get; init; }
}

public sealed class ScanRegistry
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Dictionary<string, AllowedDeleteTarget>> _byRoot =
        new(StringComparer.OrdinalIgnoreCase);

    public void ReplaceRoots(IEnumerable<string> requestedRoots, IEnumerable<CacheItem> items)
    {
        lock (_gate)
        {
            foreach (string root in requestedRoots)
            {
                string rootKey = PathNormalizer.NormalizeKey(root);
                if (!string.IsNullOrEmpty(rootKey))
                {
                    _byRoot[rootKey] = new Dictionary<string, AllowedDeleteTarget>(StringComparer.OrdinalIgnoreCase);
                }
            }

            foreach (CacheItem item in items)
            {
                string rootKey = PathNormalizer.NormalizeKey(item.Root);
                string targetKey = PathNormalizer.NormalizeKey(item.FullPath);
                if (string.IsNullOrEmpty(rootKey) || string.IsNullOrEmpty(targetKey))
                {
                    continue;
                }

                if (!_byRoot.TryGetValue(rootKey, out Dictionary<string, AllowedDeleteTarget>? map))
                {
                    map = new Dictionary<string, AllowedDeleteTarget>(StringComparer.OrdinalIgnoreCase);
                    _byRoot[rootKey] = map;
                }

                map[targetKey] = new AllowedDeleteTarget
                {
                    Root = PathNormalizer.StripTrailingSeparators(item.Root),
                    FullPath = PathNormalizer.StripTrailingSeparators(item.FullPath),
                    Category = item.Category,
                    SizeBytes = item.SizeBytes
                };
            }
        }
    }

    public AllowedDeleteTarget? Lookup(string rawPath)
    {
        string trimmed = (rawPath ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed) || !PathNormalizer.IsSafeAbsolutePath(trimmed))
        {
            return null;
        }

        string key = PathNormalizer.NormalizeKey(trimmed);
        lock (_gate)
        {
            foreach (Dictionary<string, AllowedDeleteTarget> map in _byRoot.Values)
            {
                if (map.TryGetValue(key, out AllowedDeleteTarget? target))
                {
                    return target;
                }
            }
        }

        return null;
    }

    public void RemoveTarget(string fullPath)
    {
        string key = PathNormalizer.NormalizeKey(fullPath);
        lock (_gate)
        {
            foreach (Dictionary<string, AllowedDeleteTarget> map in _byRoot.Values)
            {
                map.Remove(key);
            }
        }
    }

    public int Count => _byRoot.Values.Sum(m => m.Count);
}

public static class PathNormalizer
{
    private const FileAttributes ReparsePointMask =
        FileAttributes.ReparsePoint;

    public static string StripTrailingSeparators(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        string normalized = path.Trim().Replace('/', '\\');
        if (normalized.Length == 2 && char.IsLetter(normalized[0]) && normalized[1] == ':')
        {
            return normalized + "\\";
        }

        string trimmed = normalized.TrimEnd('\\');
        if (trimmed.Length == 2 && char.IsLetter(trimmed[0]) && trimmed[1] == ':')
        {
            return trimmed + "\\";
        }

        return string.IsNullOrEmpty(trimmed) ? normalized : trimmed;
    }

    public static string NormalizeKey(string path)
    {
        string clean = StripTrailingSeparators(path);
        return RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? clean.ToLowerInvariant()
            : clean;
    }

    public static bool IsSafeAbsolutePath(string path)
    {
        if (!Path.IsPathRooted(path))
        {
            return false;
        }

        string[] parts = path.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        foreach (string part in parts)
        {
            if (part == "..")
            {
                return false;
            }
        }

        return true;
    }

    public static string ToLongPath(string path)
    {
        string clean = StripTrailingSeparators(path);
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return clean;
        }

        if (clean.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            return clean;
        }

        if (clean.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return @"\\?\UNC\" + clean[2..];
        }

        return @"\\?\" + clean;
    }

    public static bool TryGetLinkMetadata(string path, out FileAttributes attributes, out bool isDirectory, out bool isFile)
    {
        attributes = default;
        isDirectory = false;
        isFile = false;

        string clean = StripTrailingSeparators(path);
        if (string.IsNullOrEmpty(clean))
        {
            return false;
        }

        try
        {
            FileInfo info = new(clean);
            if (!info.Exists && !Directory.Exists(clean))
            {
                return false;
            }

            attributes = File.GetAttributes(clean);
            isDirectory = (attributes & FileAttributes.Directory) != 0;
            isFile = !isDirectory;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsReparseOrSymlink(string path)
    {
        if (!TryGetLinkMetadata(path, out FileAttributes attrs, out _, out _))
        {
            return true;
        }

        return (attrs & ReparsePointMask) != 0;
    }

    public static bool IsReparseAttributes(FileAttributes attrs) =>
        (attrs & ReparsePointMask) != 0;
}

public static class CacheClassifier
{
    private static readonly string[] JsCacheNames =
    [
        ".turbo",
        ".parcel-cache",
        ".vite",
        ".next",
        ".nuxt"
    ];

    private static readonly string[] PythonCacheNames =
    [
        "__pycache__",
        ".pytest_cache"
    ];

    private static readonly string[] DotNetProjectExtensions =
    [
        ".csproj",
        ".fsproj",
        ".vbproj"
    ];

    public static CacheCategory? ClassifyDirectory(string dirName, string parentDir)
    {
        if (string.Equals(dirName, "target", StringComparison.OrdinalIgnoreCase))
        {
            return HasSiblingFile(parentDir, ["Cargo.toml"], [])
                ? CacheCategory.RustTauri
                : null;
        }

        if (string.Equals(dirName, "bin", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(dirName, "obj", StringComparison.OrdinalIgnoreCase))
        {
            return HasSiblingFile(parentDir, [], DotNetProjectExtensions)
                ? CacheCategory.DotNet
                : null;
        }

        if (string.Equals(dirName, "artifacts", StringComparison.OrdinalIgnoreCase))
        {
            if (HasSiblingFile(parentDir, ["global.json"], [".sln", ".csproj"]))
            {
                return CacheCategory.DotNetArtifacts;
            }

            string srcDir = Path.Combine(parentDir, "src");
            if (Directory.Exists(srcDir) && !PathNormalizer.IsReparseOrSymlink(srcDir) &&
                HasSiblingFile(srcDir, [], [".sln"]))
            {
                return CacheCategory.DotNetArtifacts;
            }

            return null;
        }

        if (JsCacheNames.Any(n => string.Equals(dirName, n, StringComparison.OrdinalIgnoreCase)))
        {
            return CacheCategory.JsCache;
        }

        if (PythonCacheNames.Any(n => string.Equals(dirName, n, StringComparison.OrdinalIgnoreCase)))
        {
            return CacheCategory.PythonCache;
        }

        return null;
    }

    private static bool HasSiblingFile(string parentDir, string[] exactNames, string[] extensions)
    {
        try
        {
            foreach (string file in Directory.EnumerateFiles(parentDir))
            {
                string name = Path.GetFileName(file);
                if (exactNames.Any(exact => string.Equals(name, exact, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }

                string ext = Path.GetExtension(file);
                if (extensions.Any(wanted => string.Equals(ext, wanted, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }
        }
        catch
        {
            return false;
        }

        return false;
    }
}

public sealed class BuildCacheScanner
{
    private sealed record DiscoveredDir(
        string Root,
        string FullPath,
        string RelPath,
        string ProjectName,
        CacheCategory Category
    );

    private readonly ScanRegistry _registry;

    public BuildCacheScanner(ScanRegistry registry)
    {
        _registry = registry;
    }

    public ScanReport ScanRoots(
        IEnumerable<string> roots,
        bool includeNodeModules,
        IProgress<ScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        var requestedRoots = new List<string>();
        var uniqueRoots = new List<string>();
        var seenRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string raw in roots)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string trimmed = (raw ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                continue;
            }

            string clean = PathNormalizer.StripTrailingSeparators(trimmed);
            string key = PathNormalizer.NormalizeKey(clean);
            if (!seenRoots.Add(key))
            {
                continue;
            }

            requestedRoots.Add(clean);
            if (!PathNormalizer.TryGetLinkMetadata(clean, out FileAttributes attrs, out bool isDir, out _) ||
                PathNormalizer.IsReparseAttributes(attrs) ||
                !isDir)
            {
                continue;
            }

            uniqueRoots.Add(clean);
        }

        var discovered = new List<DiscoveredDir>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var scanWarnings = new ConcurrentBag<string>();
        int scannedDirs = 0;

        foreach (string root in uniqueRoots)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var stack = new Stack<string>();
            stack.Push(root);

            while (stack.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string current = stack.Pop();
                scannedDirs++;

                if (scannedDirs % 64 == 0)
                {
                    progress?.Report(new ScanProgress(scannedDirs, discovered.Count, current));
                }

                List<string> subDirs;
                try
                {
                    subDirs = Directory.EnumerateDirectories(current).ToList();
                }
                catch (Exception ex) when (IsDirectoryEnumerationException(ex))
                {
                    scanWarnings.Add($"Could not enumerate directory '{current}': {ex.Message}");
                    continue;
                }

                foreach (string candidate in subDirs)
                {
                    if (!PathNormalizer.TryGetLinkMetadata(candidate, out FileAttributes attrs, out bool isDir, out _) ||
                        PathNormalizer.IsReparseAttributes(attrs) ||
                        !isDir)
                    {
                        continue;
                    }

                    string name = Path.GetFileName(candidate);
                    if (string.IsNullOrEmpty(name) ||
                        string.Equals(name, ".git", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (string.Equals(name, "node_modules", StringComparison.OrdinalIgnoreCase))
                    {
                        if (includeNodeModules)
                        {
                            string pKey = PathNormalizer.NormalizeKey(candidate);
                            if (seenPaths.Add(pKey))
                            {
                                (string rel, string proj) = DeriveRelAndProject(root, candidate);
                                discovered.Add(new DiscoveredDir(root, candidate, rel, proj, CacheCategory.NodeModules));
                            }
                        }
                        else
                        {
                            string nmCache = Path.Combine(candidate, ".cache");
                            if (PathNormalizer.TryGetLinkMetadata(nmCache, out FileAttributes cAttrs, out bool cDir, out _) &&
                                !PathNormalizer.IsReparseAttributes(cAttrs) &&
                                cDir)
                            {
                                string cKey = PathNormalizer.NormalizeKey(nmCache);
                                if (seenPaths.Add(cKey))
                                {
                                    (string rel, string proj) = DeriveRelAndProject(root, nmCache);
                                    discovered.Add(new DiscoveredDir(root, nmCache, rel, proj, CacheCategory.JsCache));
                                }
                            }
                        }
                        continue;
                    }

                    CacheCategory? category = CacheClassifier.ClassifyDirectory(name, current);
                    if (category is not null)
                    {
                        string pKey = PathNormalizer.NormalizeKey(candidate);
                        if (seenPaths.Add(pKey))
                        {
                            (string rel, string proj) = DeriveRelAndProject(root, candidate);
                            discovered.Add(new DiscoveredDir(root, candidate, rel, proj, category.Value));
                        }
                        continue;
                    }

                    stack.Push(candidate);
                }
            }
        }

        progress?.Report(new ScanProgress(scannedDirs, discovered.Count, "Calculating file sizes..."));

        var resultBag = new ConcurrentBag<CacheItem>();
        Parallel.ForEach(discovered, new ParallelOptions { CancellationToken = cancellationToken }, d =>
        {
            (long bytes, long files, long modifiedMs) = MeasureDirectory(d.FullPath, scanWarnings);
            resultBag.Add(new CacheItem
            {
                Id = d.FullPath.ToLowerInvariant(),
                Root = d.Root,
                RelPath = d.RelPath,
                FullPath = d.FullPath,
                ProjectName = d.ProjectName,
                Category = d.Category,
                SizeBytes = bytes,
                FileCount = files,
                ModifiedEpochMs = modifiedMs
            });
        });

        List<CacheItem> ordered = resultBag
            .OrderByDescending(i => i.SizeBytes)
            .ThenBy(i => i.RelPath, StringComparer.OrdinalIgnoreCase)
            .ToList();

        _registry.ReplaceRoots(requestedRoots, ordered);

        long totalBytes = ordered.Sum(i => i.SizeBytes);
        long totalFiles = ordered.Sum(i => i.FileCount);
        started.Stop();

        return new ScanReport(
            Items: ordered,
            TotalBytes: totalBytes,
            TotalFiles: totalFiles,
            DurationMs: started.ElapsedMilliseconds,
            ScannedRoots: uniqueRoots
        )
        {
            Warnings = scanWarnings
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(w => w, StringComparer.OrdinalIgnoreCase)
                .ToArray()
        };
    }

    public DeleteReport DeleteItems(
        IEnumerable<DeleteTarget> targets,
        bool useRecycleBin,
        IProgress<DeleteProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        var targetList = targets.ToList();
        int total = targetList.Count;
        int completed = 0;
        int deletedCount = 0;
        long freedBytes = 0;
        var failed = new List<DeleteFailure>();

        foreach (DeleteTarget target in targetList)
        {
            cancellationToken.ThrowIfCancellationRequested();

            AllowedDeleteTarget? allowed = _registry.Lookup(target.FullPath);
            string currentPathLabel = target.FullPath;

            if (allowed is null)
            {
                failed.Add(new DeleteFailure(
                    currentPathLabel,
                    "Refused to delete: target is not from an authorized scan result."));
            }
            else
            {
                currentPathLabel = allowed.FullPath;
                (bool valid, bool exists, string? errorReason) = ValidateDeleteTarget(allowed);
                if (!valid)
                {
                    failed.Add(new DeleteFailure(
                        currentPathLabel,
                        errorReason ?? "Refused to delete target."));
                }
                else if (!exists)
                {
                    _registry.RemoveTarget(allowed.FullPath);
                    deletedCount++;
                    freedBytes = SaturatingAdd(freedBytes, allowed.SizeBytes);
                }
                else
                {
                    try
                    {
                        if (useRecycleBin)
                        {
                            DeleteDirectoryToRecycleBin(allowed.FullPath);
                        }
                        else
                        {
                            DeleteDirectoryPermanently(allowed.FullPath);
                        }

                        _registry.RemoveTarget(allowed.FullPath);
                        deletedCount++;
                        freedBytes = SaturatingAdd(freedBytes, allowed.SizeBytes);
                    }
                    catch (Exception ex)
                    {
                        failed.Add(new DeleteFailure(currentPathLabel, ex.Message));
                    }
                }
            }

            completed++;
            progress?.Report(new DeleteProgress(completed, total, currentPathLabel, freedBytes));
        }

        started.Stop();
        return new DeleteReport(
            DeletedCount: deletedCount,
            FreedBytes: freedBytes,
            Failed: failed,
            DurationMs: started.ElapsedMilliseconds,
            UsedRecycleBin: useRecycleBin
        );
    }

    internal static (bool Valid, bool Exists, string? ErrorReason) ValidateDeleteTarget(AllowedDeleteTarget target)
    {
        if (!PathNormalizer.IsSafeAbsolutePath(target.FullPath) ||
            !PathNormalizer.IsSafeAbsolutePath(target.Root))
        {
            return (false, false, "Refused to delete: invalid path.");
        }

        string cleanRoot = PathNormalizer.StripTrailingSeparators(target.Root);
        string cleanTarget = PathNormalizer.StripTrailingSeparators(target.FullPath);
        string rootKey = PathNormalizer.NormalizeKey(cleanRoot);
        string targetKey = PathNormalizer.NormalizeKey(cleanTarget);

        if (string.Equals(rootKey, targetKey, StringComparison.Ordinal))
        {
            return (false, false, "Refused to delete: cannot delete workspace root.");
        }

        string rootPrefix = rootKey.EndsWith('\\') ? rootKey : rootKey + "\\";
        if (!targetKey.StartsWith(rootPrefix, StringComparison.Ordinal))
        {
            return (false, false, "Refused to delete: target is outside its scanned workspace.");
        }

        if (PathNormalizer.IsReparseOrSymlink(cleanRoot))
        {
            return (false, false, "Refused to delete: workspace root is a symlink or reparse point.");
        }

        string relativePart = cleanTarget[rootPrefix.Length..];
        string[] segments = relativePart.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        string cursor = cleanRoot;
        for (int i = 0; i < segments.Length - 1; i++)
        {
            cursor = Path.Combine(cursor, segments[i]);
            if (PathNormalizer.IsReparseOrSymlink(cursor))
            {
                return (false, false, "Refused to delete: ancestor directory is a symlink or reparse point.");
            }
        }

        if (!PathNormalizer.TryGetLinkMetadata(cleanTarget, out FileAttributes attrs, out bool isDir, out _))
        {
            return (true, false, null);
        }

        if (PathNormalizer.IsReparseAttributes(attrs))
        {
            return (false, true, "Refused to delete symlink or reparse point.");
        }

        if (!isDir)
        {
            return (false, true, "Refused to delete non-directory target.");
        }

        string dirName = Path.GetFileName(cleanTarget);
        if (string.IsNullOrEmpty(dirName) ||
            string.Equals(dirName, ".git", StringComparison.OrdinalIgnoreCase))
        {
            return (false, true, "Refused to delete protected directory.");
        }

        string? parentDir = Path.GetDirectoryName(cleanTarget);
        if (string.IsNullOrEmpty(parentDir))
        {
            return (false, true, "Refused to delete: target has no parent directory.");
        }

        bool categoryValid = target.Category switch
        {
            CacheCategory.NodeModules => string.Equals(dirName, "node_modules", StringComparison.OrdinalIgnoreCase),
            CacheCategory.JsCache =>
                CacheClassifier.ClassifyDirectory(dirName, parentDir) == CacheCategory.JsCache ||
                (string.Equals(dirName, ".cache", StringComparison.OrdinalIgnoreCase) &&
                 string.Equals(Path.GetFileName(parentDir), "node_modules", StringComparison.OrdinalIgnoreCase)),
            _ => CacheClassifier.ClassifyDirectory(dirName, parentDir) == target.Category
        };

        if (!categoryValid)
        {
            return (false, true, "Refused to delete: target is not a recognized build cache directory.");
        }

        return (true, true, null);
    }

    private static void DeleteDirectoryToRecycleBin(string path)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            DeleteDirectoryPermanently(path);
            return;
        }

        FileSystem.DeleteDirectory(
            path,
            UIOption.OnlyErrorDialogs,
            RecycleOption.SendToRecycleBin);
    }

    private static void DeleteDirectoryPermanently(string path)
    {
        string longPath = PathNormalizer.ToLongPath(path);
        try
        {
            Directory.Delete(longPath, recursive: true);
        }
        catch
        {
            ClearReadOnlyRecursive(longPath);
            Directory.Delete(longPath, recursive: true);
        }
    }

    private static void ClearReadOnlyRecursive(string rootPath)
    {
        var stack = new Stack<string>();
        stack.Push(rootPath);

        while (stack.Count > 0)
        {
            string current = stack.Pop();
            if (!PathNormalizer.TryGetLinkMetadata(current, out FileAttributes attrs, out bool isDir, out _))
            {
                continue;
            }

            if (PathNormalizer.IsReparseAttributes(attrs))
            {
                continue;
            }

            if ((attrs & FileAttributes.ReadOnly) != 0)
            {
                try
                {
                    File.SetAttributes(current, attrs & ~FileAttributes.ReadOnly);
                }
                catch
                {
                    // Ignore attribute clear failures
                }
            }

            if (isDir)
            {
                try
                {
                    foreach (string entry in Directory.EnumerateFileSystemEntries(current))
                    {
                        stack.Push(entry);
                    }
                }
                catch
                {
                    // Ignore enumeration failures
                }
            }
        }
    }

    private static bool IsDirectoryEnumerationException(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or System.Security.SecurityException;

    private static (long Bytes, long Files, long LatestEpochMs) MeasureDirectory(
        string rootDir,
        ConcurrentBag<string> scanWarnings)
    {
        long totalBytes = 0;
        long fileCount = 0;
        long latestMs = 0;

        try
        {
            DateTimeOffset rootModified = Directory.GetLastWriteTimeUtc(rootDir);
            latestMs = rootModified.ToUnixTimeMilliseconds();
        }
        catch
        {
            // Ignore timestamp errors
        }

        var stack = new Stack<string>();
        stack.Push(rootDir);

        while (stack.Count > 0)
        {
            string current = stack.Pop();
            List<string> entries;
            try
            {
                entries = Directory.EnumerateFileSystemEntries(current).ToList();
            }
            catch (Exception ex) when (IsDirectoryEnumerationException(ex))
            {
                scanWarnings.Add($"Could not enumerate directory '{current}': {ex.Message}");
                continue;
            }

            foreach (string entry in entries)
            {
                if (!PathNormalizer.TryGetLinkMetadata(entry, out FileAttributes attrs, out bool isDir, out bool isFile))
                {
                    continue;
                }

                if (PathNormalizer.IsReparseAttributes(attrs))
                {
                    continue;
                }

                try
                {
                    long ms = new DateTimeOffset(File.GetLastWriteTimeUtc(entry)).ToUnixTimeMilliseconds();
                    if (ms > latestMs)
                    {
                        latestMs = ms;
                    }
                }
                catch
                {
                    // Ignore timestamp errors
                }

                if (isDir)
                {
                    stack.Push(entry);
                }
                else if (isFile)
                {
                    try
                    {
                        FileInfo fi = new(PathNormalizer.ToLongPath(entry));
                        totalBytes = SaturatingAdd(totalBytes, fi.Length);
                        fileCount++;
                    }
                    catch
                    {
                        // Ignore unreadable files
                    }
                }
            }
        }

        return (totalBytes, fileCount, latestMs);
    }

    private static (string RelPath, string ProjectName) DeriveRelAndProject(string root, string fullPath)
    {
        string cleanRoot = PathNormalizer.StripTrailingSeparators(root);
        string cleanFull = PathNormalizer.StripTrailingSeparators(fullPath);

        string rel = cleanFull.StartsWith(cleanRoot, StringComparison.OrdinalIgnoreCase)
            ? cleanFull[cleanRoot.Length..].TrimStart('\\', '/')
            : cleanFull;

        string? firstSeg = rel.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        string projectName = !string.IsNullOrEmpty(firstSeg)
            ? firstSeg
            : Path.GetFileName(cleanRoot);

        if (string.IsNullOrEmpty(projectName))
        {
            projectName = cleanRoot;
        }

        return (rel, projectName);
    }

    private static long SaturatingAdd(long a, long b)
    {
        if (b > 0 && a > long.MaxValue - b)
        {
            return long.MaxValue;
        }
        return a + b;
    }
}
