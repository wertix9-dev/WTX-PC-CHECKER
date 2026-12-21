using System.Collections.ObjectModel;
using WtxPcCheck.Models;
using WtxPcCheck.Services;

namespace WtxPcCheck.ViewModels;

public sealed class StaffWorkspaceViewModel : ObservableObject
{
    private readonly LocalStaffBackend _backend;
    private readonly StaffAccount _actor;

    private ScanReportRecord? _selectedReport;
    private string _statusMessage = string.Empty;
    private string _newCaseTitle = string.Empty;
    private string _newCaseSubject = string.Empty;
    private string _newCodeExpiryMinutes = "15";
    private string _newCodeText = string.Empty;
    private string _newCodeInfo = string.Empty;
    private string _newStaffUsername = string.Empty;
    private string _newStaffPassword = string.Empty;
    private string _selectedNewRole = "Reviewer";
    private string _newLicenseHours = "24";
    private string _newKeyText = string.Empty;
    private string _newKeyInfo = string.Empty;

    public StaffWorkspaceViewModel(LocalStaffBackend backend, StaffAccount actor)
    {
        _backend = backend;
        _actor = actor;

        RefreshCommand = new RelayCommand(Refresh);
        CreateCaseCommand = new RelayCommand(CreateCase);
        AddStaffCommand = new RelayCommand(AddStaff);
        RevokeStaffCommand = new RelayCommand<StaffAccount>(RevokeStaff);
        CreateLicenseCommand = new RelayCommand(CreateLicense);
        RevokeLicenseCommand = new RelayCommand<LicenseKeyRecord>(RevokeLicense);
        MarkExpectedCommand = new RelayCommand<ReportFinding>(f => SetReview(f, FindingReviewState.Expected));
        MarkNeedsReviewCommand = new RelayCommand<ReportFinding>(f => SetReview(f, FindingReviewState.NeedsReview));
        MarkReviewedCommand = new RelayCommand<ReportFinding>(f => SetReview(f, FindingReviewState.Reviewed));
        DeleteReportCommand = new RelayCommand(DeleteSelectedReport);
        CopyNewCodeCommand = new RelayCommand(() => CopyText(NewCodeText));
        CopyNewKeyCommand = new RelayCommand(() => CopyText(NewKeyText));
        DismissNewCodeCommand = new RelayCommand(() => { NewCodeText = string.Empty; NewCodeInfo = string.Empty; });
        DismissNewKeyCommand = new RelayCommand(() => { NewKeyText = string.Empty; NewKeyInfo = string.Empty; });

        Refresh();
    }

    public RelayCommand RefreshCommand { get; }
    public RelayCommand CreateCaseCommand { get; }
    public RelayCommand AddStaffCommand { get; }
    public RelayCommand<StaffAccount> RevokeStaffCommand { get; }
    public RelayCommand CreateLicenseCommand { get; }
    public RelayCommand<LicenseKeyRecord> RevokeLicenseCommand { get; }
    public RelayCommand<ReportFinding> MarkExpectedCommand { get; }
    public RelayCommand<ReportFinding> MarkNeedsReviewCommand { get; }
    public RelayCommand<ReportFinding> MarkReviewedCommand { get; }
    public RelayCommand DeleteReportCommand { get; }
    public RelayCommand CopyNewCodeCommand { get; }
    public RelayCommand CopyNewKeyCommand { get; }
    public RelayCommand DismissNewCodeCommand { get; }
    public RelayCommand DismissNewKeyCommand { get; }

    public ObservableCollection<StaffAccount> StaffMembers { get; } = [];
    public ObservableCollection<ScanCaseRecord> Cases { get; } = [];
    public ObservableCollection<ScanReportRecord> Reports { get; } = [];
    public ObservableCollection<LicenseKeyRecord> LicenseKeys { get; } = [];
    public ObservableCollection<AuditEntry> AuditEntries { get; } = [];

    public IReadOnlyList<string> RoleOptions { get; } = ["Reviewer", "Admin"];

    public string ActorLine => $"{_actor.Username}  |  {_actor.RoleLabel}";
    public bool IsOwner => _actor.Role == StaffRole.Owner;
    public bool CanDeleteReports => _actor.Role is StaffRole.Owner or StaffRole.Admin;
    public string BackendModeLabel => BackendMode.ModeLabel;
    public string BackendModeDescription => BackendMode.Description;

    public string StatusMessage
    {
        get => _statusMessage;
        private set
        {
            if (SetProperty(ref _statusMessage, value)) OnPropertyChanged(nameof(HasStatusMessage));
        }
    }
    public bool HasStatusMessage => !string.IsNullOrWhiteSpace(StatusMessage);

    public string NewCaseTitle { get => _newCaseTitle; set { if (SetProperty(ref _newCaseTitle, value)) StatusMessage = string.Empty; } }
    public string NewCaseSubject { get => _newCaseSubject; set => SetProperty(ref _newCaseSubject, value); }
    public string NewCodeExpiryMinutes { get => _newCodeExpiryMinutes; set => SetProperty(ref _newCodeExpiryMinutes, value); }

    public string NewCodeText
    {
        get => _newCodeText;
        private set { if (SetProperty(ref _newCodeText, value)) OnPropertyChanged(nameof(HasNewCode)); }
    }
    public bool HasNewCode => !string.IsNullOrWhiteSpace(NewCodeText);
    public string NewCodeInfo { get => _newCodeInfo; private set => SetProperty(ref _newCodeInfo, value); }

    public string NewStaffUsername { get => _newStaffUsername; set { if (SetProperty(ref _newStaffUsername, value)) StatusMessage = string.Empty; } }
    public string NewStaffPassword { get => _newStaffPassword; set { if (SetProperty(ref _newStaffPassword, value)) StatusMessage = string.Empty; } }
    public string SelectedNewRole { get => _selectedNewRole; set => SetProperty(ref _selectedNewRole, value); }

    public string NewLicenseHours { get => _newLicenseHours; set => SetProperty(ref _newLicenseHours, value); }
    public string NewKeyText
    {
        get => _newKeyText;
        private set { if (SetProperty(ref _newKeyText, value)) OnPropertyChanged(nameof(HasNewKey)); }
    }
    public bool HasNewKey => !string.IsNullOrWhiteSpace(NewKeyText);
    public string NewKeyInfo { get => _newKeyInfo; private set => SetProperty(ref _newKeyInfo, value); }

    public ScanReportRecord? SelectedReport
    {
        get => _selectedReport;
        set
        {
            if (!SetProperty(ref _selectedReport, value)) return;
            OnPropertyChanged(nameof(HasSelectedReport));
            OnPropertyChanged(nameof(SelectedReportFindings));
            OnPropertyChanged(nameof(SelectedReportSummary));
            OnPropertyChanged(nameof(SelectedReportScope));
            OnPropertyChanged(nameof(SelectedReportReviewSummary));
        }
    }

    public bool HasSelectedReport => SelectedReport is not null;
    public IReadOnlyList<ReportFinding> SelectedReportFindings => SelectedReport?.Findings ?? (IReadOnlyList<ReportFinding>)[];
    public string SelectedReportSummary => SelectedReport is null
        ? "Select a report to review its findings."
        : $"{SelectedReport.CaseTitle}  |  Coverage: {SelectedReport.CoverageLabel}  |  Device alias: {SelectedReport.DeviceAlias}  |  App {SelectedReport.AppVersion}  |  Ruleset: {SelectedReport.RulesetVersion}  |  Received {SelectedReport.CreatedText}";
    public string SelectedReportScope => SelectedReport is null
        ? string.Empty
        : $"Scope: {SelectedReport.ScanScope}  |  Categories: {SelectedReport.Categories}  |  Files checked: {SelectedReport.FilesChecked}  |  Directories: {SelectedReport.DirectoriesChecked}  |  Inaccessible: {SelectedReport.InaccessibleCount}";
    public string SelectedReportReviewSummary => SelectedReport?.ReviewSummary ?? string.Empty;

    public void Refresh()
    {
        Replace(StaffMembers, _backend.GetStaff());
        Replace(Cases, _backend.GetCases());
        var reports = _backend.GetReports();
        Replace(Reports, reports);
        var selectedId = SelectedReport?.Id;
        SelectedReport = selectedId is null ? null : Reports.FirstOrDefault(r => r.Id == selectedId);
        Replace(LicenseKeys, _backend.GetLicenseKeys());
        Replace(AuditEntries, _backend.GetAudit());
    }

    private void CreateCase()
    {
        if (!int.TryParse(NewCodeExpiryMinutes, out var minutes)) minutes = 15;
        var result = _backend.CreateCase(_actor, NewCaseTitle, NewCaseSubject, minutes);
        if (!result.Success)
        {
            StatusMessage = result.Error;
            return;
        }

        NewCodeText = result.PlaintextCode ?? string.Empty;
        NewCodeInfo = $"Single-use code for case \"{result.Case?.Title}\". Valid until {result.Case?.ExpiresText}. It is shown once and only its hash is stored.";
        NewCodeExpiryMinutes = "15";
        NewCaseTitle = string.Empty;
        NewCaseSubject = string.Empty;
        StatusMessage = "Scan case created.";
        Refresh();
        NewCodeText = result.PlaintextCode ?? string.Empty;
    }

    private void AddStaff()
    {
        var role = string.Equals(SelectedNewRole, "Admin", StringComparison.OrdinalIgnoreCase)
            ? StaffRole.Admin
            : StaffRole.Reviewer;
        var result = _backend.AddStaff(_actor, NewStaffUsername, NewStaffPassword, role);
        if (!result.Success)
        {
            StatusMessage = result.Error;
            return;
        }

        NewStaffUsername = string.Empty;
        NewStaffPassword = string.Empty;
        StatusMessage = "Staff account created.";
        Refresh();
    }

    private void RevokeStaff(StaffAccount? account)
    {
        if (account is null) return;
        var result = _backend.RevokeStaff(_actor, account);
        StatusMessage = result.Success ? $"Revoked {account.Username}." : result.Error;
        Refresh();
    }

    private void CreateLicense()
    {
        if (!int.TryParse(NewLicenseHours, out var hours)) hours = 24;
        var result = _backend.CreateLicenseKey(_actor, hours);
        if (!result.Success)
        {
            StatusMessage = result.Error;
            return;
        }

        NewKeyText = result.PlaintextKey ?? string.Empty;
        NewKeyInfo = $"Premium activation key ({result.Key?.DurationLabel}). Shown once; only a hash is stored.";
        StatusMessage = "Premium activation key created.";
        Refresh();
        NewKeyText = result.PlaintextKey ?? string.Empty;
    }

    private void RevokeLicense(LicenseKeyRecord? key)
    {
        if (key is null) return;
        var result = _backend.RevokeLicenseKey(_actor, key);
        StatusMessage = result.Success ? "Premium activation key revoked." : result.Error;
        Refresh();
    }

    private void SetReview(ReportFinding? finding, FindingReviewState state)
    {
        if (finding is null || SelectedReport is null) return;
        var result = _backend.UpdateFindingReview(_actor, SelectedReport.Id, finding.Index, state, finding.ReviewNote);
        if (!result.Success)
        {
            StatusMessage = result.Error;
            return;
        }
        finding.ReviewState = state;
        OnPropertyChanged(nameof(SelectedReportReviewSummary));
        StatusMessage = $"Finding marked {finding.ReviewLabel}.";
    }

    private void DeleteSelectedReport()
    {
        if (SelectedReport is null) return;
        var result = _backend.DeleteReport(_actor, SelectedReport.Id);
        if (!result.Success)
        {
            StatusMessage = result.Error;
            return;
        }
        SelectedReport = null;
        StatusMessage = "Report deleted from the local development store.";
        Refresh();
    }

    private void CopyText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        try
        {
            System.Windows.Clipboard.SetText(text);
            StatusMessage = "Copied to the clipboard.";
        }
        catch
        {
            StatusMessage = "The clipboard is not available. Select and copy the text manually.";
        }
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> source)
    {
        target.Clear();
        foreach (var item in source) target.Add(item);
    }
}
