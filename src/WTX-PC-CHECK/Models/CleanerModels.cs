namespace WtxPcCheck.Models;

public sealed class CleanerCandidate : ObservableObject
{
    private bool _isSelected;

    public required string Path { get; init; }
    public required string Name { get; init; }
    public long SizeBytes { get; init; }
    public DateTime ModifiedUtc { get; init; }
    public required string Category { get; init; }
    public required string Reason { get; init; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public string SizeText => AppFormat.Bytes(SizeBytes);
    public string ModifiedText => AppFormat.Date(ModifiedUtc);
}

public sealed class CleanerScanResult
{
    public List<CleanerCandidate> Candidates { get; init; } = [];
    public long TotalBytes { get; init; }
    public int InaccessibleCount { get; init; }
    public DateTimeOffset ScannedUtc { get; init; } = DateTimeOffset.UtcNow;
    public string Note { get; init; } = string.Empty;
}
