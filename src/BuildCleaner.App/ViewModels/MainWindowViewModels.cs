using CommunityToolkit.Mvvm.ComponentModel;

namespace BuildCleaner.App.ViewModels;

public sealed partial class CategoryFilterOption : ObservableObject
{
    public required string Key { get; init; }
    public required string Label { get; init; }
    public required string AccentHex { get; init; }

    [ObservableProperty]
    private int _count;

    [ObservableProperty]
    private long _bytes;

    [ObservableProperty]
    private string _formattedSummary = "0";

    [ObservableProperty]
    private bool _isSelected;

    public void UpdateStats(int count, long bytes, string formattedBytes)
    {
        Count = count;
        Bytes = bytes;
        FormattedSummary = count > 0 ? formattedBytes : "0";
    }
}

public sealed partial class WorkspaceEntryItem : ObservableObject
{
    public required string RootPath { get; init; }
    public required string DisplayName { get; init; }

    [ObservableProperty]
    private int _itemCount;

    [ObservableProperty]
    private bool _isActiveFilter;
}

public sealed partial class ScanResultRowItem : ObservableObject
{
    public required string Id { get; init; }
    public required string Root { get; init; }
    public required string RelPath { get; init; }
    public required string FullPath { get; init; }
    public required string ProjectName { get; init; }
    public required string CategoryLabel { get; init; }
    public required string CategoryBadgeHex { get; init; }
    public required long SizeBytes { get; init; }
    public required string FormattedSize { get; init; }
    public required long FileCount { get; init; }
    public required string FormattedFiles { get; init; }
    public required long ModifiedEpochMs { get; init; }
    public required string ModifiedRelative { get; init; }
    public required double BarWidthRatio { get; init; }

    [ObservableProperty]
    private bool _isSelected;
}

public sealed record ToastNotification(
    string Id,
    string Variant,
    string Title,
    string? Description
);
