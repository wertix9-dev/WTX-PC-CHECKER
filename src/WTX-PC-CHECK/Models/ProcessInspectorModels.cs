namespace WtxPcCheck.Models;

public enum InspectorState
{
    Idle,
    Running,
    Completed,
    Incomplete,
    Failed,
    Unavailable
}

public sealed class RobloxProcessCandidate
{
    public required string Name { get; init; }
    public int ProcessId { get; init; }
    public string? ExecutablePath { get; init; }
    public DateTime? StartTime { get; init; }
    public SignatureInfo Signature { get; init; } = new();
    public bool LooksOfficial { get; init; }
    public string PublisherDisplay => Signature.Subject ?? "Publisher unavailable";
    public string PathDisplay => ExecutablePath ?? "Path unavailable (access denied or protected process)";
    public string IdentityDisplay => LooksOfficial ? "Official Roblox client (path + signature)" : "Unverified Roblox-named process";
    public string StartTimeDisplay => StartTime is null ? "Unknown" : AppFormat.Date(StartTime.Value);
}

public sealed class RobloxModuleInfo
{
    public required string Name { get; init; }
    public string Path { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public SignatureInfo Signature { get; init; } = new();
    public string? Sha256 { get; init; }
    public string? HashNote { get; init; }
    public bool IsReviewLocation { get; init; }
    public string LocationReason { get; init; } = string.Empty;

    public string SizeText => AppFormat.Bytes(SizeBytes);
    public string PublisherDisplay => Signature.Subject ?? "No publisher certificate";
    public string LocationTone => IsReviewLocation ? "Warning" : "Neutral";
    public string HashDisplay => Sha256 ?? HashNote ?? "Not computed";
}

public sealed class RobloxProcessInspectionResult
{
    public InspectorState State { get; init; } = InspectorState.Idle;
    public string Message { get; init; } = string.Empty;
    public RobloxProcessCandidate? Process { get; init; }
    public List<RobloxModuleInfo> Modules { get; init; } = [];
    public List<string> ModulesAddedDuringInspection { get; init; } = [];
    public List<string> ModulesRemovedDuringInspection { get; init; } = [];
    public int ModuleCountAtStart { get; init; }
    public int ModuleCountAtEnd { get; init; }
    public DateTimeOffset StartedUtc { get; init; }
    public DateTimeOffset CompletedUtc { get; init; }
    public bool AccessDenied { get; init; }
    public bool ProcessEnded { get; init; }
    public bool WindowsOnly => true;
}
