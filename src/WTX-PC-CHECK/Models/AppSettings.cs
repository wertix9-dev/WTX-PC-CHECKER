namespace WtxPcCheck.Models;

public sealed class AppSettings
{
    public bool AutomaticUpdates { get; set; } = true;
    public int UpdateIntervalHours { get; set; } = 6;
    public bool ReduceMotion { get; set; }
    public bool ScanHistoryEnabled { get; set; }
    public DateTimeOffset? LastUpdateCheckUtc { get; set; }
    public bool ScheduledScansEnabled { get; set; }
    public bool ScheduledScansPaused { get; set; }
    public int ScheduledScanIntervalHours { get; set; } = 24;
    public DateTimeOffset? LastScheduledScanUtc { get; set; }
    public int CpuWorkerCount { get; set; } = 2;
    public bool HighPerformanceMode { get; set; }

    public AppSettings Clone() => new()
    {
        AutomaticUpdates = AutomaticUpdates,
        UpdateIntervalHours = UpdateIntervalHours,
        ReduceMotion = ReduceMotion,
        ScanHistoryEnabled = ScanHistoryEnabled,
        LastUpdateCheckUtc = LastUpdateCheckUtc,
        ScheduledScansEnabled = ScheduledScansEnabled,
        ScheduledScansPaused = ScheduledScansPaused,
        ScheduledScanIntervalHours = ScheduledScanIntervalHours,
        LastScheduledScanUtc = LastScheduledScanUtc,
        CpuWorkerCount = CpuWorkerCount,
        HighPerformanceMode = HighPerformanceMode
    };
}

public sealed class SettingsLoadResult
{
    public required AppSettings Settings { get; init; }
    public string? Warning { get; init; }
}

