using System.Text.Json.Serialization;

namespace WtxPcCheck.Models;

public enum StaffRole
{
    Owner,
    Admin,
    Reviewer
}

public sealed class StaffAccount
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Username { get; set; } = string.Empty;
    public StaffRole Role { get; set; } = StaffRole.Reviewer;
    public string PasswordHash { get; set; } = string.Empty;
    public string Salt { get; set; } = string.Empty;
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastLoginUtc { get; set; }
    public DateTimeOffset? RevokedUtc { get; set; }

    [JsonIgnore] public bool IsRevoked => RevokedUtc is not null;
    [JsonIgnore] public string RoleLabel => Role switch
    {
        StaffRole.Owner => "Owner",
        StaffRole.Admin => "Admin",
        _ => "Reviewer"
    };
    [JsonIgnore] public string StatusLabel => IsRevoked ? "Revoked" : "Active";
    [JsonIgnore] public string StatusTone => IsRevoked ? "Danger" : "Positive";
}

public sealed class ScanCaseRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = string.Empty;
    public string SubjectLabel { get; set; } = string.Empty;
    public string CreatedBy { get; set; } = string.Empty;
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresUtc { get; set; } = DateTimeOffset.UtcNow.AddMinutes(15);
    public string CodeHash { get; set; } = string.Empty;
    public DateTimeOffset? CodeUsedUtc { get; set; }
    public DateTimeOffset? CodeRevokedUtc { get; set; }
    public string? ReportId { get; set; }

    [JsonIgnore] public string StatusLabel
    {
        get
        {
            if (CodeRevokedUtc is not null) return "Revoked";
            if (CodeUsedUtc is not null) return "Used";
            if (DateTimeOffset.UtcNow > ExpiresUtc) return "Expired";
            return "Active";
        }
    }
    [JsonIgnore] public string StatusTone => StatusLabel switch
    {
        "Active" => "Positive",
        "Used" => "Neutral",
        _ => "Warning"
    };
    [JsonIgnore] public string CreatedText => CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
    [JsonIgnore] public string ExpiresText => ExpiresUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
    [JsonIgnore] public bool HasReport => !string.IsNullOrWhiteSpace(ReportId);
    [JsonIgnore] public string ReportLabel => HasReport ? "Report received" : "Waiting for report";
    [JsonIgnore] public string CodeStateLabel => CodeRevokedUtc is not null
        ? "Code revoked"
        : CodeUsedUtc is not null
            ? $"Code used {CodeUsedUtc.Value.ToLocalTime():HH:mm}"
            : DateTimeOffset.UtcNow > ExpiresUtc
                ? "Code expired"
                : $"Code active until {ExpiresUtc.ToLocalTime():HH:mm}";
}

public sealed class ReportInaccessibleArea
{
    public string Path { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
}

public sealed class ReportFinding : ObservableObject
{
    private FindingReviewState _reviewState = FindingReviewState.NeedsReview;
    private string _reviewNote = string.Empty;

    public int Index { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public string FileType { get; set; } = string.Empty;
    public string Explanation { get; set; } = string.Empty;
    public string Evidence { get; set; } = string.Empty;
    public string DetectionMethod { get; set; } = string.Empty;
    public string Limitations { get; set; } = string.Empty;
    public string ReportCategory { get; set; } = "Warning";
    public string ClassificationLabel { get; set; } = string.Empty;
    public string RiskLabel { get; set; } = "Info";
    public string ConfidenceLabel { get; set; } = string.Empty;
    public string? Sha256 { get; set; }
    public string? SignatureSummary { get; set; }
    public long SizeBytes { get; set; }
    public DateTime ModifiedUtc { get; set; }

    public FindingReviewState ReviewState
    {
        get => _reviewState;
        set
        {
            if (SetProperty(ref _reviewState, value))
            {
                OnPropertyChanged(nameof(ReviewLabel));
                OnPropertyChanged(nameof(ReviewTone));
            }
        }
    }

    public string ReviewNote
    {
        get => _reviewNote;
        set => SetProperty(ref _reviewNote, value);
    }

    [JsonIgnore] public string ReviewLabel => ReviewState switch
    {
        FindingReviewState.Expected => "Expected",
        FindingReviewState.Reviewed => "Reviewed",
        _ => "Needs review"
    };
    [JsonIgnore] public string ReviewTone => ReviewState switch
    {
        FindingReviewState.Expected => "Positive",
        FindingReviewState.Reviewed => "Neutral",
        _ => "Warning"
    };
    [JsonIgnore] public string SizeText => AppFormat.Bytes(SizeBytes);
    [JsonIgnore] public string ModifiedText => AppFormat.Date(ModifiedUtc);
}

public sealed class ScanReportRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string CaseId { get; set; } = string.Empty;
    public string CaseTitle { get; set; } = string.Empty;
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public string DeviceAlias { get; set; } = string.Empty;
    public string AppVersion { get; set; } = string.Empty;
    public string RulesetVersion { get; set; } = string.Empty;
    public string CoverageStatus { get; set; } = "Incomplete";
    public string ScanScope { get; set; } = string.Empty;
    public string Categories { get; set; } = string.Empty;
    public long FilesChecked { get; set; }
    public long DirectoriesChecked { get; set; }
    public int InaccessibleCount { get; set; }
    public List<ReportFinding> Findings { get; set; } = [];
    public List<ReportInaccessibleArea> InaccessibleAreas { get; set; } = [];
    public string StaffNote { get; set; } = string.Empty;

    [JsonIgnore] public bool IsIncomplete => !string.Equals(CoverageStatus, "Completed", StringComparison.OrdinalIgnoreCase);
    [JsonIgnore] public string CoverageLabel => IsIncomplete ? "Incomplete" : "Completed";
    [JsonIgnore] public string CoverageTone => IsIncomplete ? "Warning" : "Positive";
    [JsonIgnore] public string CreatedText => CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
    [JsonIgnore] public string SummaryLine => $"{CaseTitle}  |  {CoverageLabel}  |  {Findings.Count} finding(s)  |  {CreatedText}";
    [JsonIgnore] public int NeedsReviewCount => Findings.Count(f => f.ReviewState == FindingReviewState.NeedsReview);
    [JsonIgnore] public int ExpectedCount => Findings.Count(f => f.ReviewState == FindingReviewState.Expected);
    [JsonIgnore] public int ReviewedCount => Findings.Count(f => f.ReviewState == FindingReviewState.Reviewed);
    [JsonIgnore] public string ReviewSummary => $"{Findings.Count} finding(s)  |  {NeedsReviewCount} need review  |  {ExpectedCount} expected  |  {ReviewedCount} reviewed";
}

public sealed class LicenseKeyRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string KeyHash { get; set; } = string.Empty;
    public string Last4 { get; set; } = string.Empty;
    public int DurationHours { get; set; } = 24;
    public string CreatedBy { get; set; } = string.Empty;
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresUtc { get; set; } = DateTimeOffset.UtcNow.AddHours(24);
    public DateTimeOffset? RevokedUtc { get; set; }
    public DateTimeOffset? RedeemedUtc { get; set; }

    [JsonIgnore] public string StatusLabel
    {
        get
        {
            if (RevokedUtc is not null) return "Revoked";
            if (RedeemedUtc is not null) return "Redeemed";
            if (DateTimeOffset.UtcNow > ExpiresUtc) return "Expired";
            return "Unredeemed";
        }
    }
    [JsonIgnore] public string StatusTone => StatusLabel switch
    {
        "Unredeemed" => "Positive",
        "Revoked" => "Danger",
        _ => "Warning"
    };
    [JsonIgnore] public string KeyDisplay => $"WTX-••••-••••-{Last4}";
    [JsonIgnore] public string DurationLabel => DurationHours switch
    {
        1 => "1 hour",
        6 => "6 hours",
        12 => "12 hours",
        24 => "24 hours",
        _ when DurationHours % 24 == 0 => $"{DurationHours / 24} days",
        _ => $"{DurationHours} hours"
    };
    [JsonIgnore] public string CreatedText => CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
    [JsonIgnore] public string ExpiresText => ExpiresUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
    [JsonIgnore] public bool IsRevocable => RevokedUtc is null;
}

public sealed class AuditEntry
{
    public DateTimeOffset TimestampUtc { get; set; } = DateTimeOffset.UtcNow;
    public string Actor { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    [JsonIgnore] public string TimestampText => TimestampUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
    [JsonIgnore] public string Line => $"{TimestampText}  |  {Actor}  |  {Action}  |  {Detail}";
}

public sealed class LocalBackendData
{
    public List<StaffAccount> Staff { get; set; } = [];
    public List<ScanCaseRecord> Cases { get; set; } = [];
    public List<ScanReportRecord> Reports { get; set; } = [];
    public List<LicenseKeyRecord> LicenseKeys { get; set; } = [];
    public List<AuditEntry> Audit { get; set; } = [];
}
