namespace BuildCleaner.Core.Models;

public enum CacheCategory
{
    RustTauri,
    DotNet,
    DotNetArtifacts,
    JsCache,
    PythonCache,
    NodeModules
}

public enum SortMode
{
    SizeDesc,
    ModifiedDesc,
    PathAsc
}

public sealed record CacheItem
{
    public required string Id { get; init; }
    public required string Root { get; init; }
    public required string RelPath { get; init; }
    public required string FullPath { get; init; }
    public required string ProjectName { get; init; }
    public required CacheCategory Category { get; init; }
    public required long SizeBytes { get; init; }
    public required long FileCount { get; init; }
    public required long ModifiedEpochMs { get; init; }
}

public sealed record ScanProgress(
    int ScannedDirs,
    int FoundCount,
    string CurrentPath
);

public sealed record ScanReport(
    IReadOnlyList<CacheItem> Items,
    long TotalBytes,
    long TotalFiles,
    long DurationMs,
    IReadOnlyList<string> ScannedRoots
)
{
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
}

public sealed record DeleteTarget(
    string FullPath,
    long SizeBytes
);

public sealed record DeleteProgress(
    int Completed,
    int Total,
    string CurrentPath,
    long FreedBytes
);

public sealed record DeleteFailure(
    string FullPath,
    string Reason
);

public sealed record DeleteReport(
    int DeletedCount,
    long FreedBytes,
    IReadOnlyList<DeleteFailure> Failed,
    long DurationMs,
    bool UsedRecycleBin
);

public sealed record WindowState
{
    public double Width { get; set; } = 1260;
    public double Height { get; set; } = 780;
    public int? X { get; set; }
    public int? Y { get; set; }
    public bool Maximized { get; set; }
}

public sealed record PortableSettings
{
    public List<string> Workspaces { get; set; } = [];
    public bool IncludeNodeModules { get; set; }
    public bool UseRecycleBin { get; set; } = true;
    public SortMode SortMode { get; set; } = SortMode.SizeDesc;
    public bool AutoCheckUpdate { get; set; } = true;
    public string? EncryptedToken { get; set; }
}
