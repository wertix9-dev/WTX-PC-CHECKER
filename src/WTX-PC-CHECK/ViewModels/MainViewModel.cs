using System.IO;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using WtxPcCheck.Models;
using WtxPcCheck.Services;
using WtxPcCheck.Views;

namespace WtxPcCheck.ViewModels;

public enum ScanUiState
{
    Idle,
    Running,
    Completed,
    Cancelled,
    Failed
}

public sealed record NavigationItem(string Key, string Label, string IconData);

public sealed record FindingFilterOption(string Key, string Label);

public sealed class ScanHistoryEntry
{
    public DateTimeOffset CompletedUtc { get; set; }
    public string CoverageStatus { get; set; } = "Completed";
    public string Categories { get; set; } = string.Empty;
    public int RootCount { get; set; }
    public long FilesChecked { get; set; }
    public int FindingCount { get; set; }
    public int HighCount { get; set; }
    public int MediumCount { get; set; }
    public int InaccessibleCount { get; set; }
    public double DurationSeconds { get; set; }
}

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly SettingsService _settingsService = new();
    private readonly IndicatorDatabase _indicators = IndicatorDatabase.LoadEmbedded();
    private readonly ScanEngine _scanEngine;
    private readonly SecurityStatusService _securityService;
    private readonly DefenderScanService _defenderService = new();
    private readonly UpdateConfiguration _updateConfiguration = new();
    private readonly UpdateService _updateService;
    private readonly UpdateApplyService _updateApplyService = new();
    private readonly DispatcherTimer _updateTimer;
    private readonly DispatcherTimer _scanTimer;
    private readonly DispatcherTimer _defenderTimer;

    private CancellationTokenSource? _scanCts;
    private CancellationTokenSource? _securityCts;
    private CancellationTokenSource? _defenderCts;
    private CancellationTokenSource? _updateCts;
    private Stopwatch? _scanStopwatch;
    private Stopwatch? _defenderStopwatch;
    private int _scanSequence;
    private bool _disposed;
    private bool _drivesInitialized;

    private string? _pendingStagedPath;
    private string? _pendingSha256;
    private string? _pendingVersion;
    private string? _pendingReleaseNotes;
    private bool _deferredUpdatePrompt;
    private bool _updateBusy;
    private UpdateManifest? _startupDownloadManifest;

    private ScanUiState _scanState;
    private long _filesChecked;
    private long _directoriesChecked;
    private int _inaccessibleCount;
    private string _currentPath = string.Empty;
    private string _scanElapsedText = "0s";
    private string _lastScanText = string.Empty;
    private bool _hasScanOutcome;
    private bool _findingLimitReached;
    private long _luaFilesChecked;
    private long _peFilesChecked;
    private long _hashChecksPerformed;
    private long _signatureChecksPerformed;
    private long _reparsePointsSkipped;
    private long _cloudFilesSkipped;
    private string _inaccessibleTruncationNote = string.Empty;
    private string _noticeText = string.Empty;
    private bool _hasNotice;
    private string _currentPageKey = "dashboard";
    private FindingFilterOption _selectedFilter;
    private SecurityOverview _security = new();
    private bool _isSecurityChecking;
    private DefenderScanResult _defenderResult = new();
    private UpdateSnapshot _update = new();
    private string _defenderProgressText = string.Empty;
    private string _scanSummaryText = string.Empty;
    private string _scanScopeDisplay = string.Empty;
    private string _scannedAreasDisplay = string.Empty;
    private string _defenderCurrentRoot = string.Empty;
    private bool _scanRobloxExecutables = true;
    private bool _scanLuaScripts = true;
    private bool _includeWindowsSecurity = true;
    private bool _isPaused;
    private ScanPauseController? _pauseController;
    private ScanProfileKind _activeProfileKind = ScanProfileKind.Roblox;
    private ScanProfileOption? _selectedProfileOption;
    private bool _applyingProfilePreset;
    private bool _suppressProfilePresetOnPageChange;
    private long _jarFilesChecked;
    private long _minecraftArchivesInspected;
    private long _minecraftModsReviewed;
    private string _archiveTruncationNote = string.Empty;
    private string _scanConfigurationSummary = string.Empty;

    private readonly LocalStaffBackend _staffBackend = new();
    private StaffAccount? _staffAccount;
    private bool _isAuthenticated;
    private bool _isStaffMode;
    private bool _isParticipantMode;
    private string _participantCaseId = string.Empty;
    private string _participantCaseTitle = string.Empty;
    private string _participantResultTitle = string.Empty;
    private string _participantResultDetail = string.Empty;
    private string _participantResultTone = "Neutral";
    private bool _activityFindingsAdded;
    private bool _referenceLimitationAdded;

    public MainViewModel(AppSettings settings, string? startupWarning, UpdateCheckOutcome? startupUpdate)
    {
        Settings = settings;
        _update = new UpdateSnapshot { CheckedUtc = settings.LastUpdateCheckUtc };
        _scanEngine = new ScanEngine(_indicators);
        _securityService = new SecurityStatusService(_indicators);
        _updateService = new UpdateService(_updateConfiguration);
        Auth = new AuthViewModel(_staffBackend, OnStaffAuthenticated, OnParticipantConsentGiven);

        NavigationItems =
        [
            new NavigationItem("dashboard", "Dashboard", "M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z"),
            new NavigationItem("cases", "Scan Cases & Reports", "M4,4 H20 V20 H4 Z M8,9 H16 M8,13 H16 M8,17 H12"),
            new NavigationItem("roblox", "Roblox PC Check", "M5,5 H19 V19 H5 Z M8,8 H16 V16 H8 Z M9,3 L9,6 M15,3 L15,6 M9,18 L9,21 M15,18 L15,21"),
            new NavigationItem("inspector", "Roblox Process Inspector", "M4,12 H8 L10,6 L14,18 L16,12 H20 M12,3 A9,9 0 1 0 12,21 A9,9 0 1 0 12,3"),
            new NavigationItem("settings", "Settings", "M12,8 A4,4 0 1 0 12,16 A4,4 0 1 0 12,8 M12,2 V5 M12,19 V22 M2,12 H5 M19,12 H22 M5,5 L7,7 M17,17 L19,19 M19,5 L17,7 M7,17 L5,19"),
            new NavigationItem("about", "About", "M12,3 A9,9 0 1 0 12,21 A9,9 0 1 0 12,3 M12,11 V16 M12,8 V8.1")
        ];

        ProfileOptions =
        [
            new ScanProfileOption(ScanProfileKind.Roblox, "Roblox Scan", "Focus on Roblox installation and user folders, executor/loader indicators, client integrity, Lua script context, and Roblox-related system activity."),
            new ScanProfileOption(ScanProfileKind.Custom, "Custom Folder Scan", "Scan only the folders you add, with Roblox-focused checks applied to those folders.")
        ];
        _selectedProfileOption = ProfileOptions.First(p => p.Kind == ScanProfileKind.Roblox);

        GameProfiles = [];

        LoadCommonFolders();
        LoadGameFolders();

        FindingFilters =
        [
            new FindingFilterOption("all", "All"),
            new FindingFilterOption("roblox", "Roblox"),
            new FindingFilterOption("known", "Confirmed"),
            new FindingFilterOption("suspicious", "Suspicious"),
            new FindingFilterOption("unknown", "Warning / unknown"),
            new FindingFilterOption("integrity", "Integrity / unable"),
            new FindingFilterOption("activity", "Activity"),
            new FindingFilterOption("malware", "Malware")
        ];
        _selectedFilter = FindingFilters[0];

        FindingsView = CollectionViewSource.GetDefaultView(Findings);
        FindingsView.Filter = FilterFinding;
        RobloxModulesView = CollectionViewSource.GetDefaultView(RobloxModules);
        RobloxModulesView.Filter = FilterModule;
        Findings.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasFindings));
            OnPropertyChanged(nameof(FindingCountText));
            OnPropertyChanged(nameof(HighCountText));
            OnPropertyChanged(nameof(MediumCountText));
            OnPropertyChanged(nameof(LowCountText));
            OnPropertyChanged(nameof(FindingsEmptyText));
            OnPropertyChanged(nameof(HasVisibleFindings));
            OnPropertyChanged(nameof(PcStatusLabel));
            OnPropertyChanged(nameof(PcStatusDetail));
            OnPropertyChanged(nameof(PcStatusTone));
            OnPropertyChanged(nameof(FindingsReviewSummary));
        };

        RefreshDrives(initial: true);
        AddNotice(startupWarning);
        ApplyInitialUpdate(startupUpdate);

        _scanTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _scanTimer.Tick += (_, _) =>
        {
            if (_scanStopwatch is not null) ScanElapsedText = AppFormat.Duration(_scanStopwatch.Elapsed);
        };
        _defenderTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _defenderTimer.Tick += (_, _) =>
        {
            if (_defenderStopwatch is not null && IsDefenderScanning)
                DefenderProgressText = $"Windows Defender is scanning {_defenderCurrentRoot}  |  {AppFormat.Duration(_defenderStopwatch.Elapsed)}";
        };

        _updateTimer = new DispatcherTimer();
        _updateTimer.Tick += async (_, _) =>
        {
            if (!AutomaticUpdates || _updateBusy) return;
            await CheckForUpdatesAsync(automatic: true);
        };
        ConfigureUpdateTimer();

        StartScanCommand = new AsyncRelayCommand(StartScanAsync, () => !IsBusy);
        CancelScanCommand = new RelayCommand(CancelScan, () => IsScanning);
        PauseScanCommand = new RelayCommand(PauseScan, () => IsScanning && !IsPaused);
        ResumeScanCommand = new RelayCommand(ResumeScan, () => IsScanning && IsPaused);
        RunDefenderScanCommand = new AsyncRelayCommand(RunDefenderScanAsync, () => !IsBusy);
        CancelDefenderScanCommand = new RelayCommand(CancelDefenderScan, () => IsDefenderScanning);
        RefreshSecurityCommand = new AsyncRelayCommand(RefreshSecurityAsync, () => !IsSecurityChecking);
        CheckUpdatesCommand = new AsyncRelayCommand(() => CheckForUpdatesAsync(automatic: false), () => !_updateBusy);
        InstallUpdateCommand = new AsyncRelayCommand(InstallPendingUpdateAsync, () => CanInstallUpdate && !IsBusy);
        RefreshDrivesCommand = new RelayCommand(RefreshScanLocations, () => !IsBusy);
        SelectFixedDrivesCommand = new RelayCommand(SelectFixedDrives, () => !IsBusy);
        ClearDriveSelectionCommand = new RelayCommand(ClearDriveSelection, () => !IsBusy);
        ClearLocationsCommand = new RelayCommand(ClearLocations, () => !IsBusy);
        AddCustomFolderCommand = new AsyncRelayCommand(AddCustomFolderAsync, () => !IsBusy);
        RemoveCustomFolderCommand = new RelayCommand<ScanLocationOption>(RemoveCustomFolder, _ => !IsBusy);
        ViewFindingDetailsCommand = new RelayCommand<ScanFinding>(OpenFindingDetails);
        OpenFindingLocationCommand = new RelayCommand<ScanFinding>(OpenFindingLocation);
        OpenStartupLocationCommand = new RelayCommand<StartupEntry>(OpenStartupLocation);
        OpenProcessLocationCommand = new RelayCommand<RunningProcessInfo>(OpenProcessLocation);
        CloseResultsCommand = new RelayCommand(CloseResults, () => HasScanOutcome && !IsScanning);
        DismissNoticeCommand = new RelayCommand(DismissNotice);
        OpenWindowsSecurityCommand = new RelayCommand(OpenWindowsSecurity);
        OpenWindowsUpdateCommand = new RelayCommand(OpenWindowsUpdate);
        OpenLocalDataFolderCommand = new RelayCommand(OpenLocalDataFolder);
        OpenDiscordCommand = new RelayCommand(OpenDiscord);
        OpenDeveloperPanelCommand = new RelayCommand(OpenDeveloperPanel);
        RefreshRobloxProcessesCommand = new RelayCommand(RefreshRobloxProcesses, () => !IsInspecting);
        InspectRobloxProcessCommand = new AsyncRelayCommand(InspectRobloxProcessAsync, () => SelectedRobloxProcess is not null && !IsInspecting);
        CancelInspectionCommand = new RelayCommand(CancelInspection, () => IsInspecting);
        OpenModuleLocationCommand = new RelayCommand<RobloxModuleInfo>(OpenModuleLocation);
        MarkFindingExpectedCommand = new RelayCommand<ScanFinding>(f => SetFindingReview(f, FindingReviewState.Expected));
        MarkFindingReviewedCommand = new RelayCommand<ScanFinding>(f => SetFindingReview(f, FindingReviewState.Reviewed));
        SignOutCommand = new RelayCommand(SignOutStaff);
        SignOutCommand.RaiseCanExecuteChanged();
        MarkFindingNeedsReviewCommand = new RelayCommand<ScanFinding>(f => SetFindingReview(f, FindingReviewState.NeedsReview));
        ExportReportCommand = new AsyncRelayCommand(ExportReportAsync, () => HasScanOutcome && !IsBusy);
        ScanCleanerCommand = new AsyncRelayCommand(ScanCleanerAsync, () => !IsCleanerScanning && !IsBusy);
        RecycleCleanerSelectionCommand = new AsyncRelayCommand(RecycleCleanerSelectionAsync, () => CleanerCandidates.Any(c => c.IsSelected) && !IsCleanerScanning);
        OpenCleanerItemCommand = new RelayCommand<CleanerCandidate>(OpenCleanerItem);
        SetUpdateIntervalCommand = new RelayCommand<string?>(SetUpdateInterval);
        QuickPresetCommand = new RelayCommand(() => ApplyRobloxPreset(lua: false, security: false, includeCustom: false));
        GamingPresetCommand = new RelayCommand(() => ApplyRobloxPreset(lua: true, security: true, includeCustom: false));
        FullPresetCommand = new RelayCommand(() => ApplyRobloxPreset(lua: true, security: true, includeCustom: true));
        NavigateCommand = new RelayCommand<string?>(Navigate);
        NavigateScanCommand = new RelayCommand(OpenScanWorkspace);
        NavigateSettingsCommand = new RelayCommand(() => Navigate("settings"));
        StartFullScanSetupCommand = new RelayCommand(OpenFullScanSetup);
        RefreshUpdateConfigurationState();
        ApplyProfilePreset(ScanProfileKind.Roblox, updatePage: false);
        InstallUpdateCommand.RaiseCanExecuteChanged();
        SystemParameters.StaticPropertyChanged += SystemParameters_StaticPropertyChanged;
    }

    public AppSettings Settings { get; }
    public IReadOnlyList<NavigationItem> NavigationItems { get; }
    public IReadOnlyList<FindingFilterOption> FindingFilters { get; }
    public IReadOnlyList<ScanProfileOption> ProfileOptions { get; }
    public ObservableCollection<DriveOption> Drives { get; } = [];
    public ObservableCollection<ScanLocationOption> GameFolders { get; } = [];
    public ObservableCollection<ScanLocationOption> CommonFolders { get; } = [];
    public ObservableCollection<ScanLocationOption> CustomFolders { get; } = [];
    public ObservableCollection<ScanFinding> Findings { get; } = [];
    public ObservableCollection<InaccessibleArea> InaccessibleAreas { get; } = [];
    public ObservableCollection<ArchiveIssue> ArchiveIssues { get; } = [];
    public ObservableCollection<GameProfile> GameProfiles { get; }
    public ObservableCollection<RobloxProcessCandidate> RobloxProcesses { get; } = [];
    public ObservableCollection<RobloxModuleInfo> RobloxModules { get; } = [];
    public ObservableCollection<CleanerCandidate> CleanerCandidates { get; } = [];
    public ICollectionView FindingsView { get; }
    public ICollectionView RobloxModulesView { get; }

    public RelayCommand<ScanFinding> ViewFindingDetailsCommand { get; }
    public RelayCommand<ScanFinding> OpenFindingLocationCommand { get; }
    public RelayCommand<StartupEntry> OpenStartupLocationCommand { get; }
    public RelayCommand<RunningProcessInfo> OpenProcessLocationCommand { get; }
    public AsyncRelayCommand StartScanCommand { get; }
    public RelayCommand CancelScanCommand { get; }
    public RelayCommand PauseScanCommand { get; }
    public RelayCommand ResumeScanCommand { get; }
    public AsyncRelayCommand RunDefenderScanCommand { get; }
    public RelayCommand CancelDefenderScanCommand { get; }
    public AsyncRelayCommand RefreshSecurityCommand { get; }
    public AsyncRelayCommand CheckUpdatesCommand { get; }
    public AsyncRelayCommand InstallUpdateCommand { get; }
    public RelayCommand RefreshDrivesCommand { get; }
    public RelayCommand SelectFixedDrivesCommand { get; }
    public RelayCommand ClearDriveSelectionCommand { get; }
    public RelayCommand ClearLocationsCommand { get; }
    public AsyncRelayCommand AddCustomFolderCommand { get; }
    public RelayCommand<ScanLocationOption> RemoveCustomFolderCommand { get; }
    public RelayCommand CloseResultsCommand { get; }
    public RelayCommand DismissNoticeCommand { get; }
    public RelayCommand OpenWindowsSecurityCommand { get; }
    public RelayCommand OpenWindowsUpdateCommand { get; }
    public RelayCommand OpenLocalDataFolderCommand { get; }
    public RelayCommand OpenDiscordCommand { get; }
    public RelayCommand OpenDeveloperPanelCommand { get; }
    public RelayCommand RefreshRobloxProcessesCommand { get; }
    public AsyncRelayCommand InspectRobloxProcessCommand { get; }
    public RelayCommand CancelInspectionCommand { get; }
    public RelayCommand<RobloxModuleInfo> OpenModuleLocationCommand { get; }
    public RelayCommand<ScanFinding> MarkFindingExpectedCommand { get; }
    public RelayCommand<ScanFinding> MarkFindingReviewedCommand { get; }
    public RelayCommand SignOutCommand { get; }
    public AuthViewModel Auth { get; }
    public StaffWorkspaceViewModel? StaffWorkspace { get; private set; }
    public string StaffActorLine => _staffAccount is null ? "Not signed in" : $"{_staffAccount.Username}  |  {_staffAccount.RoleLabel}";
    public RelayCommand<ScanFinding> MarkFindingNeedsReviewCommand { get; }
    public AsyncRelayCommand ExportReportCommand { get; }
    public AsyncRelayCommand ScanCleanerCommand { get; }
    public AsyncRelayCommand RecycleCleanerSelectionCommand { get; }
    public RelayCommand<CleanerCandidate> OpenCleanerItemCommand { get; }
    public RelayCommand<string?> SetUpdateIntervalCommand { get; }
    public RelayCommand QuickPresetCommand { get; }
    public RelayCommand GamingPresetCommand { get; }
    public RelayCommand FullPresetCommand { get; }
    public RelayCommand<string?> NavigateCommand { get; }
    public RelayCommand NavigateScanCommand { get; }
    public RelayCommand NavigateSettingsCommand { get; }
    public RelayCommand StartFullScanSetupCommand { get; }

    public string CurrentPageKey
    {
        get => _currentPageKey;
        set
        {
            if (!SetProperty(ref _currentPageKey, value)) return;
            OnPropertyChanged(nameof(IsDashboardPage));
            OnPropertyChanged(nameof(IsScanPage));
            OnPropertyChanged(nameof(IsSettingsPage));
            OnPropertyChanged(nameof(IsAboutPage));
            OnPropertyChanged(nameof(IsProfilesPage));
            OnPropertyChanged(nameof(IsInspectorPage));
            OnPropertyChanged(nameof(IsSecurityCenterPage));
            OnPropertyChanged(nameof(IsCleanerPage));
            OnPropertyChanged(nameof(IsCasesPage));
            OnPropertyChanged(nameof(IsReportSentPage));
            OnPropertyChanged(nameof(CurrentPageTitle));
            OnPropertyChanged(nameof(CurrentPageSubtitle));

            if (!_suppressProfilePresetOnPageChange && value == "roblox")
            {
                ApplyProfilePreset(ScanProfileKindForPage(value), updatePage: false, resetSelections: true);
            }
        }
    }

    public bool IsDashboardPage => CurrentPageKey == "dashboard";
    public bool IsScanPage => CurrentPageKey == "roblox";
    public bool IsCasesPage => CurrentPageKey == "cases";
    public bool IsReportSentPage => CurrentPageKey == "report-sent";
    public bool IsSettingsPage => CurrentPageKey == "settings";
    public bool IsAboutPage => CurrentPageKey == "about";
    public bool IsProfilesPage => false;
    public bool IsInspectorPage => CurrentPageKey == "inspector";
    public bool IsSecurityCenterPage => false;
    public bool IsCleanerPage => false;

    public bool IsAuthenticated
    {
        get => _isAuthenticated;
        private set
        {
            if (SetProperty(ref _isAuthenticated, value)) OnPropertyChanged(nameof(ShowStaffChrome));
        }
    }

    public bool IsStaffMode
    {
        get => _isStaffMode;
        private set
        {
            if (SetProperty(ref _isStaffMode, value)) OnPropertyChanged(nameof(ShowStaffChrome));
        }
    }

    public bool IsParticipantMode => _isParticipantMode;
    public bool ShowStaffChrome => IsAuthenticated && IsStaffMode;

    public string ParticipantCaseTitle => _participantCaseTitle;
    public string ParticipantResultTitle
    {
        get => _participantResultTitle;
        private set => SetProperty(ref _participantResultTitle, value);
    }
    public string ParticipantResultDetail
    {
        get => _participantResultDetail;
        private set => SetProperty(ref _participantResultDetail, value);
    }
    public string ParticipantResultTone
    {
        get => _participantResultTone;
        private set => SetProperty(ref _participantResultTone, value);
    }
    public bool IsLocalDevelopmentMode => BackendMode.IsLocalDevelopment;
    public string BackendModeLabel => BackendMode.ModeLabel;
    public string BackendModeDescription => BackendMode.Description;

    public string CurrentPageTitle => IsScanPage
        ? ActiveProfileTitle
        : CurrentPageKey switch
        {
            "cases" => "Scan Cases & Reports",
            "settings" => "Settings",
            "about" => "About",
            "inspector" => "Roblox Process Inspector",
            "report-sent" => "Scan Report",
            _ => "Dashboard"
        };

    public string CurrentPageSubtitle => IsScanPage
        ? ActiveProfileDescription
        : CurrentPageKey switch
        {
            "cases" => "Create single-use scan codes, review reports, and manage local staff access. Local development mode stores data on this PC only.",
            "settings" => "Updates, motion, and local preferences.",
            "about" => "Purpose, privacy, detection limits, licensing, and update configuration.",
            "inspector" => "Read-only review of the official Roblox client and its loaded modules. Windows only, no memory inspection.",
            "report-sent" => "The consented Roblox scan result delivered to staff.",
            _ => "Roblox-focused local PC check. Findings are review indicators, not proof."
        };

    public void Navigate(string? key)
    {
        if (!IsAuthenticated) return;
        var allowed = IsStaffMode
            ? new[] { "dashboard", "cases", "roblox", "inspector", "settings", "about" }
            : new[] { "roblox" };
        if (key is null || !allowed.Contains(key)) return;
        CurrentPageKey = key;
        if (key == "inspector" && RobloxProcesses.Count == 0 && !IsInspecting)
            RefreshRobloxProcesses();
    }

    private static ScanProfileKind ScanProfileKindForPage(string key) => key switch
    {
        "roblox" => ScanProfileKind.Roblox,
        _ => ScanProfileKind.Custom
    };

    private static string PageKeyForProfile(ScanProfileKind kind) => kind switch
    {
        ScanProfileKind.Roblox => "roblox",
        _ => "roblox"
    };

    public ScanProfileOption? SelectedProfile
    {
        get => _selectedProfileOption;
        set
        {
            if (value is null || ReferenceEquals(value, _selectedProfileOption)) return;
            _selectedProfileOption = value;
            OnPropertyChanged();
            ApplyProfilePreset(
                value.Kind,
                updatePage: true,
                resetSelections: true);
        }
    }

    public ScanProfileKind ActiveProfileKind => _activeProfileKind;
    public string ActiveProfileTitle => _selectedProfileOption?.Label ?? "Roblox Scan";
    public string ActiveProfileDescription => _selectedProfileOption?.Description ?? "Review Roblox-related locations on this PC.";
    public string ActiveProfileShortTitle => _activeProfileKind == ScanProfileKind.Custom ? "Custom folder check" : "Roblox check";

    public void ApplyProfilePreset(ScanProfileKind kind, bool updatePage, bool resetSelections = true)
    {
        if (_applyingProfilePreset) return;
        _applyingProfilePreset = true;
        try
        {
            _activeProfileKind = kind == ScanProfileKind.Custom ? ScanProfileKind.Custom : ScanProfileKind.Roblox;
            _selectedProfileOption = ProfileOptions.FirstOrDefault(p => p.Kind == _activeProfileKind) ?? _selectedProfileOption;
            OnPropertyChanged(nameof(SelectedProfile));
            OnPropertyChanged(nameof(ActiveProfileKind));
            OnPropertyChanged(nameof(ActiveProfileTitle));
            OnPropertyChanged(nameof(ActiveProfileDescription));
            OnPropertyChanged(nameof(ActiveProfileShortTitle));
            OnPropertyChanged(nameof(CurrentPageTitle));
            OnPropertyChanged(nameof(CurrentPageSubtitle));

            if (updatePage)
            {
                _suppressProfilePresetOnPageChange = true;
                CurrentPageKey = PageKeyForProfile(kind);
                _suppressProfilePresetOnPageChange = false;
            }

            if (resetSelections) ApplyProfileSelections(kind);
            RaiseScopeProperties();
            RaiseScanConfigurationProperties();
        }
        finally
        {
            _applyingProfilePreset = false;
        }
    }

    public void OpenScanWorkspace()
    {
        _suppressProfilePresetOnPageChange = true;
        CurrentPageKey = PageKeyForProfile(_activeProfileKind);
        _suppressProfilePresetOnPageChange = false;
    }

    private void ApplyRobloxPreset(bool lua, bool security, bool includeCustom)
    {
        if (IsParticipantMode) return;
        _activeProfileKind = ScanProfileKind.Roblox;
        _selectedProfileOption = ProfileOptions.FirstOrDefault(p => p.Kind == ScanProfileKind.Roblox);
        OnPropertyChanged(nameof(SelectedProfile));
        OnPropertyChanged(nameof(ActiveProfileTitle));
        OnPropertyChanged(nameof(ActiveProfileDescription));
        OnPropertyChanged(nameof(ActiveProfileShortTitle));
        ScanRobloxExecutables = true;
        ScanLuaScripts = lua;
        IncludeWindowsSecurity = security;
        foreach (var drive in Drives) drive.IsSelected = false;
        foreach (var location in CommonFolders) location.IsSelected = false;
        foreach (var location in GameFolders)
            location.IsSelected = location.Kind == ScanLocationKind.Roblox;
        foreach (var location in CustomFolders)
            location.IsSelected = includeCustom;
        RaiseScopeProperties();
        RaiseScanConfigurationProperties();
        _suppressProfilePresetOnPageChange = true;
        CurrentPageKey = "roblox";
        _suppressProfilePresetOnPageChange = false;
    }

    public void OpenFullScanSetup()
    {
        ApplyProfilePreset(ScanProfileKind.Roblox, updatePage: true, resetSelections: true);
    }

    public bool HasNotice => _hasNotice;
    public string NoticeText => _noticeText;

    private void AddNotice(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        _noticeText = text;
        _hasNotice = true;
        OnPropertyChanged(nameof(NoticeText));
        OnPropertyChanged(nameof(HasNotice));
    }

    private void DismissNotice()
    {
        _hasNotice = false;
        OnPropertyChanged(nameof(HasNotice));
    }

    public string VersionText => AppInfo.VersionLabel;
    public string ProductName => AppInfo.ProductName;
    public string PublisherName => AppInfo.Publisher;
    public string BrandLine => EditionInfo.BrandLine;
    public string EditionName => EditionInfo.Name;
    public string EditionLabel => EditionInfo.EditionLabel;
    public string EditionDescription => EditionInfo.EditionDescription;
    public string DiscordInvite => EditionInfo.DiscordInvite;
    public string PurchaseChannel => EditionInfo.PurchaseChannel;
    public string PurchaseMessage => EditionInfo.PurchaseMessage;
    public string WebsiteStatus => EditionInfo.WebsiteStatus;
    public bool LicensingConfigured => EditionInfo.LicensingConfigured;
    public string LicensingStatus => EditionInfo.LicensingConfigured
        ? "Licensing service configured."
        : "No production licensing server is configured. The single Premium edition uses local development mode: the owner can issue and revoke hashed activation keys, and staff/report data stays on this PC. Purchases are arranged manually through the WTX Discord #buy-here channel. No payment processing or device fingerprint is used.";
    public string DeveloperPanelStatus => EditionInfo.LicensingConfigured
        ? "Staff workspace available to authorized staff."
        : "The staff workspace is available in local development mode with owner/staff sign-in and role checks on the local store. Production backend authorization, MFA, and remote licensing still require a deployed server. There are no default admin credentials.";

    private void OpenDeveloperPanel()
    {
        if (IsStaffMode)
        {
            Navigate("cases");
            return;
        }

        MessageDialog.Show(Owner, "Staff workspace",
            "The staff workspace is protected by sign-in. Sign in with an owner or staff account to create scan cases, issue codes, and review consented reports. " +
            "In local development mode these accounts and reports are stored only on this PC.",
            "OK", null);
    }

    private void OpenDiscord()
    {
        try
        {
            Process.Start(new ProcessStartInfo(EditionInfo.DiscordInvite) { UseShellExecute = true });
        }
        catch
        {
            MessageDialog.Show(Owner, "Discord link",
                $"The Discord invite could not be opened automatically. Open this address in your browser: {EditionInfo.DiscordInvite}",
                "OK", null, warning: true);
        }
    }

    public void RefreshDrives(bool initial)
    {
        var previouslySelected = Drives.Where(d => d.IsSelected).Select(d => d.RootPath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var drive in Drives) drive.PropertyChanged -= DriveOnPropertyChanged;
        Drives.Clear();

        List<DriveInfo> discovered;
        try
        {
            discovered = DriveInfo.GetDrives()
                .Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable or DriveType.Network)
                .OrderBy(d => d.DriveType == DriveType.Fixed ? 0 : d.DriveType == DriveType.Removable ? 1 : 2)
                .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch
        {
            discovered = [];
        }

        foreach (var drive in discovered)
        {
            var option = new DriveOption(drive);
            option.PropertyChanged += DriveOnPropertyChanged;
            if (initial || !_drivesInitialized)
                option.IsSelected = option.IsFixed;
            else
                option.IsSelected = previouslySelected.Contains(option.RootPath);
            Drives.Add(option);
        }

        _drivesInitialized = true;
        RaiseScopeProperties();
    }

    private void DriveOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DriveOption.IsSelected))
            RaiseScopeProperties();
    }

    private void LocationOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ScanLocationOption.IsSelected))
            RaiseScopeProperties();
    }

    private void SelectFixedDrives()
    {
        foreach (var drive in Drives) drive.IsSelected = drive.IsFixed;
        RaiseScopeProperties();
    }

    private void ClearDriveSelection()
    {
        foreach (var drive in Drives) drive.IsSelected = false;
        RaiseScopeProperties();
    }

    private void ClearLocations()
    {
        foreach (var drive in Drives) drive.IsSelected = false;
        foreach (var location in CommonFolders.Concat(GameFolders).Concat(CustomFolders))
            location.IsSelected = false;
        RaiseScopeProperties();
    }

    private void RefreshScanLocations()
    {
        RefreshDrives(initial: false);
        LoadGameFolders();
    }

    private void LoadCommonFolders()
    {
        foreach (var location in CommonFolders) location.PropertyChanged -= LocationOnPropertyChanged;
        CommonFolders.Clear();
        RaiseScopeProperties();
    }

    private void LoadGameFolders()
    {
        foreach (var location in GameFolders) location.PropertyChanged -= LocationOnPropertyChanged;
        GameFolders.Clear();
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        AddLocation(GameFolders, "Roblox installation and versions", Path.Combine(localAppData, "Roblox"), ScanLocationKind.Roblox);
        AddLocation(GameFolders, "Roblox user folder", Path.Combine(userProfile, "Roblox"), ScanLocationKind.Roblox);
        AddLocation(GameFolders, "Roblox AppData (Local)", Path.Combine(localAppData, "Roblox"), ScanLocationKind.Roblox);

        foreach (var option in GameFolders)
            option.IsSelected = _activeProfileKind == ScanProfileKind.Roblox && option.Kind == ScanLocationKind.Roblox;
        RaiseScopeProperties();
    }

    private void AddLocation(ObservableCollection<ScanLocationOption> target, string label, string path, ScanLocationKind kind)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;
        if (target.Any(l => l.Path.Equals(path, StringComparison.OrdinalIgnoreCase))) return;
        var option = new ScanLocationOption { Label = label, Path = path, Kind = kind };
        option.PropertyChanged += LocationOnPropertyChanged;
        target.Add(option);
    }

    private async Task AddCustomFolderAsync()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Select a folder to scan",
            Multiselect = true
        };
        if (dialog.ShowDialog(Owner) != true) return;
        foreach (var folder in dialog.FolderNames)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) continue;
            if (CustomFolders.Any(l => l.Path.Equals(folder, StringComparison.OrdinalIgnoreCase))) continue;
            var option = new ScanLocationOption
            {
                Label = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
                Path = folder,
                Kind = ScanLocationKind.Custom,
                IsCustom = true,
                IsSelected = true
            };
            option.PropertyChanged += LocationOnPropertyChanged;
            CustomFolders.Add(option);
        }
        await Task.CompletedTask;
        RaiseScopeProperties();
    }

    private void RemoveCustomFolder(ScanLocationOption? option)
    {
        if (option is null) return;
        option.PropertyChanged -= LocationOnPropertyChanged;
        CustomFolders.Remove(option);
        RaiseScopeProperties();
    }

    private void RaiseScopeProperties()
    {
        OnPropertyChanged(nameof(HasSelectedDrives));
        OnPropertyChanged(nameof(SelectedDriveCount));
        OnPropertyChanged(nameof(SelectedScopeSummary));
        OnPropertyChanged(nameof(SelectedRootsDisplay));
        OnPropertyChanged(nameof(SelectedDrives));
        OnPropertyChanged(nameof(SelectedRoots));
        OnPropertyChanged(nameof(HasScanLocations));
        OnPropertyChanged(nameof(HasSelectedFileCategories));
        OnPropertyChanged(nameof(ProfileChecksSummary));
        OnPropertyChanged(nameof(SelectedCategorySummary));
        OnPropertyChanged(nameof(CanStartConfiguredScan));
        StartScanCommand?.RaiseCanExecuteChanged();
        RunDefenderScanCommand?.RaiseCanExecuteChanged();
    }

    public IReadOnlyList<DriveOption> SelectedDrives => Drives.Where(d => d.IsSelected).ToList();
    public bool HasSelectedDrives => Drives.Any(d => d.IsSelected);
    public int SelectedDriveCount => Drives.Count(d => d.IsSelected);
    public IReadOnlyList<ScanLocationOption> SelectedLocations =>
        CommonFolders.Concat(GameFolders).Concat(CustomFolders).Where(l => l.IsSelected).ToList();
    public IReadOnlyList<string> SelectedRoots => BuildScanRoots();
    public bool HasScanLocations => SelectedRoots.Count > 0;
    public bool HasGameFolders => GameFolders.Count > 0;
    public bool HasCommonFolders => CommonFolders.Count > 0;
    public bool HasCustomFolders => CustomFolders.Count > 0;
    public string SelectedRootsDisplay => SelectedRoots.Count == 0 ? "No scan locations selected" : string.Join(", ", SelectedRoots);
    public string SelectedScopeSummary
    {
        get
        {
            var roots = SelectedRoots;
            if (roots.Count == 0) return "No scan locations selected";
            var driveBytes = Drives.Where(d => d.IsSelected).Sum(d => d.TotalBytes);
            var suffix = driveBytes > 0 ? $"  |  {AppFormat.Bytes(driveBytes)} of local drives" : "";
            return $"{roots.Count} location{(roots.Count == 1 ? "" : "s")} selected{suffix}";
        }
    }

    public bool ScanRobloxExecutables
    {
        get => _scanRobloxExecutables;
        set { if (SetProperty(ref _scanRobloxExecutables, value)) RaiseScanConfigurationProperties(); }
    }

    public bool ScanLuaScripts
    {
        get => _scanLuaScripts;
        set { if (SetProperty(ref _scanLuaScripts, value)) RaiseScanConfigurationProperties(); }
    }

    public bool ScanMinecraftJars
    {
        get => false;
        set { _ = value; }
    }

    public bool DetectMinecraftCheatIndicators
    {
        get => false;
        set { _ = value; }
    }

    public bool IncludeWindowsSecurity
    {
        get => _includeWindowsSecurity;
        set { if (SetProperty(ref _includeWindowsSecurity, value)) RaiseScanConfigurationProperties(); }
    }

    public bool HasSelectedFileCategories => ScanRobloxExecutables || ScanLuaScripts;

    public bool CanStartConfiguredScan => HasSelectedFileCategories
        ? HasScanLocations
        : IncludeWindowsSecurity;

    public string SelectedCategorySummary
    {
        get
        {
            var labels = new List<string>();
            if (ScanRobloxExecutables) labels.Add("Roblox executors, loaders, and client integrity");
            if (ScanLuaScripts) labels.Add("Lua script context review");
            if (IncludeWindowsSecurity) labels.Add("Windows security overview");
            return labels.Count == 0 ? "No scan categories selected" : string.Join("  |  ", labels);
        }
    }

    public string ProfileChecksSummary
    {
        get
        {
            var categories = new List<string>();
            if (ScanRobloxExecutables) categories.Add("Roblox executable, loader, and client-integrity indicators");
            if (ScanLuaScripts) categories.Add("static Lua script context review");
            if (IncludeWindowsSecurity) categories.Add("Windows security, startup entries, and running processes");
            var categoryText = categories.Count == 0
                ? "No categories are selected."
                : string.Join("; ", categories) + ".";
            return $"{ActiveProfileDescription} {categoryText} Locations: {SelectedScopeSummary}. " +
                   "A privacy confirmation is shown before scanning.";
        }
    }

    public string GameProfilesSummary
    {
        get
        {
            var supported = GameProfiles.Count(p => p.Status == GameProfileStatus.Supported);
            var limited = GameProfiles.Count(p => p.Status is GameProfileStatus.Limited or GameProfileStatus.Experimental);
            var enabled = GameProfiles.Count(p => p.IsEnabled);
            return $"{GameProfiles.Count} profiles listed  |  {supported} supported  |  {limited} limited/experimental  |  {enabled} enabled";
        }
    }

    public string GameProfilesHonestyNote =>
        "A profile is only marked Supported when this build performs game-specific local checks for it. " +
        "Limited profiles are candidates without configured rules; they can still be reviewed with generic local file checks, " +
        "but WTX PC CHECKER does not claim reliable detection for them. No profile executes game files, inspects game memory, or interferes with anti-cheat.";

    private void RaiseGameProfileProperties()
    {
        OnPropertyChanged(nameof(GameProfilesSummary));
    }

    private void ApplyProfileSelections(ScanProfileKind kind)
    {
        ScanRobloxExecutables = true;
        ScanLuaScripts = true;
        IncludeWindowsSecurity = true;

        foreach (var drive in Drives)
            drive.IsSelected = false;

        foreach (var location in CommonFolders)
            location.IsSelected = false;

        foreach (var location in GameFolders)
            location.IsSelected = kind != ScanProfileKind.Custom && location.Kind == ScanLocationKind.Roblox;
    }

    private void RaiseScanConfigurationProperties()
    {
        OnPropertyChanged(nameof(ScanRobloxExecutables));
        OnPropertyChanged(nameof(ScanLuaScripts));
        OnPropertyChanged(nameof(ScanMinecraftJars));
        OnPropertyChanged(nameof(DetectMinecraftCheatIndicators));
        OnPropertyChanged(nameof(IncludeWindowsSecurity));
        OnPropertyChanged(nameof(HasSelectedFileCategories));
        OnPropertyChanged(nameof(CanStartConfiguredScan));
        OnPropertyChanged(nameof(SelectedCategorySummary));
        OnPropertyChanged(nameof(ProfileChecksSummary));
        OnPropertyChanged(nameof(CurrentPageTitle));
        OnPropertyChanged(nameof(CurrentPageSubtitle));
    }
    private IReadOnlyList<string> BuildScanRoots()
    {
        var paths = new List<string>();
        paths.AddRange(Drives.Where(d => d.IsSelected).Select(d => d.RootPath));
        paths.AddRange(SelectedLocations.Select(l => l.Path));
        var ordered = paths
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => p.Length)
            .ToList();
        var result = new List<string>();
        foreach (var path in ordered)
        {
            var normalized = NormalizePath(path);
            var covered = result.Any(existing => IsSameOrChild(existing, normalized));
            if (!covered) result.Add(path);
        }
        return result;
    }

    private static string NormalizePath(string path)
    {
        try
        {
            return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
    }

    private static bool IsSameOrChild(string parent, string candidate)
    {
        var normalizedParent = NormalizePath(parent);
        var normalizedCandidate = NormalizePath(candidate);
        if (normalizedParent.Equals(normalizedCandidate, StringComparison.OrdinalIgnoreCase))
            return true;
        return normalizedCandidate.StartsWith(normalizedParent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    public bool IsScanning => ScanState == ScanUiState.Running;
    public ScanUiState ScanState
    {
        get => _scanState;
        private set
        {
            if (!SetProperty(ref _scanState, value)) return;
            OnPropertyChanged(nameof(IsScanning));
            OnPropertyChanged(nameof(IsBusy));
            OnPropertyChanged(nameof(ShowScanMetrics));
            OnPropertyChanged(nameof(ScanActivityActive));
            OnPropertyChanged(nameof(PcStatusLabel));
            OnPropertyChanged(nameof(PcStatusDetail));
            OnPropertyChanged(nameof(PcStatusTone));
            OnPropertyChanged(nameof(ScanStatusLabel));
            OnPropertyChanged(nameof(ScanStatusDetail));
            OnPropertyChanged(nameof(FindingsEmptyText));
            CancelScanCommand?.RaiseCanExecuteChanged();
            StartScanCommand?.RaiseCanExecuteChanged();
            PauseScanCommand?.RaiseCanExecuteChanged();
            ResumeScanCommand?.RaiseCanExecuteChanged();
            RunDefenderScanCommand?.RaiseCanExecuteChanged();
            RefreshDrivesCommand?.RaiseCanExecuteChanged();
            SelectFixedDrivesCommand?.RaiseCanExecuteChanged();
            ClearDriveSelectionCommand?.RaiseCanExecuteChanged();
            ClearLocationsCommand?.RaiseCanExecuteChanged();
            AddCustomFolderCommand?.RaiseCanExecuteChanged();
            RemoveCustomFolderCommand?.RaiseCanExecuteChanged();
            CloseResultsCommand?.RaiseCanExecuteChanged();
            InstallUpdateCommand?.RaiseCanExecuteChanged();
        }
    }

    public bool IsBusy => IsScanning || IsDefenderScanning;
    public bool ShowScanMetrics => IsScanning || HasScanOutcome;
    public bool HasScanOutcome
    {
        get => _hasScanOutcome;
        private set
        {
            if (!SetProperty(ref _hasScanOutcome, value)) return;
            OnPropertyChanged(nameof(ShowResults));
            OnPropertyChanged(nameof(ShowScanMetrics));
            CloseResultsCommand?.RaiseCanExecuteChanged();
            ExportReportCommand?.RaiseCanExecuteChanged();
        }
    }

    public bool ShowResults => HasScanOutcome || Findings.Count > 0;
    public long FilesChecked
    {
        get => _filesChecked;
        private set
        {
            if (!SetProperty(ref _filesChecked, value)) return;
            OnPropertyChanged(nameof(FilesCheckedText));
        }
    }
    public string FilesCheckedText => AppFormat.Count(FilesChecked);
    public long DirectoriesChecked
    {
        get => _directoriesChecked;
        private set
        {
            if (!SetProperty(ref _directoriesChecked, value)) return;
            OnPropertyChanged(nameof(DirectoriesCheckedText));
        }
    }
    public string DirectoriesCheckedText => AppFormat.Count(DirectoriesChecked);
    public int InaccessibleCount
    {
        get => _inaccessibleCount;
        private set
        {
            if (!SetProperty(ref _inaccessibleCount, value)) return;
            OnPropertyChanged(nameof(InaccessibleCountText));
        }
    }
    public string InaccessibleCountText => AppFormat.Count(InaccessibleCount);
    public string CurrentPath
    {
        get => _currentPath;
        private set => SetProperty(ref _currentPath, value);
    }
    public string ScanElapsedText
    {
        get => _scanElapsedText;
        private set => SetProperty(ref _scanElapsedText, value);
    }
    public string LastScanText
    {
        get => _lastScanText;
        private set => SetProperty(ref _lastScanText, value);
    }
    public string ScanSummaryText
    {
        get => _scanSummaryText;
        private set => SetProperty(ref _scanSummaryText, value);
    }
    public string ScanScopeDisplay
    {
        get => _scanScopeDisplay;
        private set => SetProperty(ref _scanScopeDisplay, value);
    }
    public string ScannedAreasDisplay
    {
        get => _scannedAreasDisplay;
        private set => SetProperty(ref _scannedAreasDisplay, value);
    }
    public string InaccessibleTruncationNote
    {
        get => _inaccessibleTruncationNote;
        private set => SetProperty(ref _inaccessibleTruncationNote, value);
    }
    public string ArchiveTruncationNote
    {
        get => _archiveTruncationNote;
        private set => SetProperty(ref _archiveTruncationNote, value);
    }
    public string ArchiveIssueCountText => AppFormat.Count(ArchiveIssues.Count);
    public bool HasArchiveIssues => ArchiveIssues.Count > 0;
    public bool HasMinecraftScanData => _jarFilesChecked > 0 || Findings.Any(f => f.Category == FindingCategory.MinecraftReview);
    public string JarFilesCheckedText => AppFormat.Count(_jarFilesChecked);
    public string MinecraftArchivesText => AppFormat.Count(_minecraftArchivesInspected);
    public string MinecraftModsReviewedText => AppFormat.Count(_minecraftModsReviewed);
    public string MinecraftSummaryText
    {
        get
        {
            if (_jarFilesChecked == 0) return "No Minecraft JAR archives were checked in this scan.";
            var known = Findings.Count(f => f.Classification == FindingClassification.KnownCheatClient);
            var unknown = Findings.Count(f => f.Category == FindingCategory.MinecraftReview && f.Classification is FindingClassification.UnknownFile or FindingClassification.LikelyLegitimateMod);
            return $"{JarFilesCheckedText} JAR files checked | {MinecraftArchivesText} archives inspected | {MinecraftModsReviewedText} mod review items | {known} known cheat indicator{(known == 1 ? "" : "s")} | {unknown} unknown/legitimate mod{(unknown == 1 ? "" : "s")}.";
        }
    }
    public bool FindingLimitReached
    {
        get => _findingLimitReached;
        private set => SetProperty(ref _findingLimitReached, value);
    }
    public string FindingCountText => AppFormat.Count(Findings.Count);
    public string HighCountText => AppFormat.Count(Findings.Count(f => f.Risk == RiskLevel.High));
    public string MediumCountText => AppFormat.Count(Findings.Count(f => f.Risk == RiskLevel.Medium));
    public string LowCountText => AppFormat.Count(Findings.Count(f => f.Risk is RiskLevel.Low or RiskLevel.Info));
    public bool HasFindings => Findings.Count > 0;

    public string ScanStatusLabel => ScanState switch
    {
        ScanUiState.Running when IsPaused => "Paused",
        ScanUiState.Running => "Scanning",
        ScanUiState.Cancelled => "Scan incomplete",
        ScanUiState.Failed => "Scan stopped",
        ScanUiState.Completed => HasFindings ? "Review needed" : "Scan finished",
        _ => "Not scanned"
    };

    public string PcStatusLabel => ScanState switch
    {
        ScanUiState.Running when IsPaused => "Scan paused",
        ScanUiState.Running => "Scan in progress",
        ScanUiState.Cancelled => "Scan incomplete",
        ScanUiState.Failed => "Scan stopped",
        ScanUiState.Completed => HasFindings ? "Review needed" : "No items flagged",
        _ => "Not checked yet"
    };

    public string PcStatusDetail => ScanState switch
    {
        ScanUiState.Running when IsPaused => "The scan is paused. The file count stays at the last completed boundary; resume to continue. Windows Defender scans can be cancelled but not paused.",
        ScanUiState.Running => "WTX PC CHECKER is checking the selected locations. The file count and current path come from the running scan.",
        ScanUiState.Cancelled => "The scan was stopped before it finished. Results are partial, and no conclusion about this PC can be drawn.",
        ScanUiState.Failed => "The scan stopped because of an unexpected error. No conclusion about this PC can be drawn.",
        ScanUiState.Completed when HasFindings =>
            $"{Findings.Count} item{(Findings.Count == 1 ? "" : "s")} matched review indicators. Indicators are not proof of malware. Review each item, its detection method, and its limitations.",
        ScanUiState.Completed =>
            "No review indicators were flagged in the areas that could be read. This does not mean the PC is clean. Some files may have been inaccessible, and detection is not perfect.",
        _ => "Run a scan to review selected locations. WTX PC CHECKER never guarantees that a PC is clean or that every threat has been found."
    };

    public string PcStatusTone => ScanState switch
    {
        ScanUiState.Running when IsPaused => "Warning",
        ScanUiState.Running => "Active",
        ScanUiState.Cancelled or ScanUiState.Failed => "Danger",
        ScanUiState.Completed when HasFindings => "Warning",
        ScanUiState.Completed => "Positive",
        _ => "Neutral"
    };

    public string ScanStatusDetail => ScanState switch
    {
        ScanUiState.Running when IsPaused => "Paused. Resume to continue the local scan.",
        ScanUiState.Running => "Files are being inspected locally. The current path below reflects the scan's actual position.",
        ScanUiState.Completed => ScanSummaryText,
        ScanUiState.Cancelled => "The scan was cancelled. Any findings shown are partial and the inaccessible-area list may be incomplete.",
        ScanUiState.Failed => ScanSummaryText,
        _ => "Choose categories and locations, then start a scan. A privacy confirmation appears before every scan."
    };

    private void RaiseScanCounters()
    {
        OnPropertyChanged(nameof(ScanStatusLabel));
        OnPropertyChanged(nameof(ScanStatusDetail));
        OnPropertyChanged(nameof(PcStatusLabel));
        OnPropertyChanged(nameof(PcStatusDetail));
        OnPropertyChanged(nameof(PcStatusTone));
        OnPropertyChanged(nameof(HasFindings));
        OnPropertyChanged(nameof(FindingCountText));
        OnPropertyChanged(nameof(HighCountText));
        OnPropertyChanged(nameof(MediumCountText));
        OnPropertyChanged(nameof(LowCountText));
        OnPropertyChanged(nameof(FindingsEmptyText));
        OnPropertyChanged(nameof(HasVisibleFindings));
    }

    private async Task StartScanAsync()
    {
        if (IsBusy) return;
        if (!HasSelectedFileCategories && !IncludeWindowsSecurity)
        {
            MessageDialog.Show(Owner, "Select a scan category",
                "No scan category is selected. Choose at least one Roblox or Windows security category before starting.",
                "OK", null, warning: true);
            return;
        }

        var roots = BuildScanRoots();
        if (HasSelectedFileCategories && roots.Count == 0)
        {
            MessageDialog.Show(Owner, "Select at least one location",
                "No scan location is selected. Select a drive, detected game folder, common folder, or add a custom folder before starting.",
                "Open locations", "Cancel", warning: true);
            return;
        }

        if (!IsParticipantMode && !PrivacyDialog.Show(Owner, EffectiveReduceMotion)) return;

        CloseResultsInternal();
        _activityFindingsAdded = false;
        _referenceLimitationAdded = false;
        OpenScanWorkspace();
        CurrentPath = string.Empty;
        ScanElapsedText = "0s";
        ScanSummaryText = string.Empty;
        HasScanOutcome = false;
        ScanState = ScanUiState.Running;
        IsPaused = false;
        ScanScopeDisplay = roots.Count == 0
            ? "Windows security check only"
            : string.Join(", ", roots);
        ScanConfigurationSummary = SelectedCategorySummary;
        _scanStopwatch = Stopwatch.StartNew();
        _scanTimer.Start();
        _pauseController = new ScanPauseController();

        var sequence = ++_scanSequence;
        _scanCts = new CancellationTokenSource();
        var token = _scanCts.Token;
        var request = new ScanRequest
        {
            Roots = HasSelectedFileCategories ? roots : [],
            ScanRobloxExecutables = IsParticipantMode || ScanRobloxExecutables,
            ScanLuaScripts = IsParticipantMode || ScanLuaScripts,
            AnalyzeLuaContents = IsParticipantMode || ScanLuaScripts,
            ScanMinecraftJars = false,
            DetectMinecraftCheatIndicators = false,
            ReviewMinecraftJars = false,
            DeepRobloxScan = IsParticipantMode || ScanRobloxExecutables,
            MaxFindings = 1000,
            MaxMinecraftReviewFindings = 0
        };

        var progress = new Progress<ScanProgress>(value =>
        {
            if (sequence != _scanSequence || !IsScanning) return;
            ApplyProgress(value);
        });
        var findingProgress = new Progress<ScanFinding>(finding =>
        {
            if (sequence != _scanSequence || !IsScanning) return;
            Findings.Add(finding);
            OnPropertyChanged(nameof(HasVisibleFindings));
            OnPropertyChanged(nameof(FindingsEmptyText));
        });

        ScanOutcome? outcome = null;
        try
        {
            outcome = await Task.Run(
                () => _scanEngine.Scan(request, progress, findingProgress, token, _pauseController),
                token);
        }
        catch (OperationCanceledException)
        {
            if (sequence == _scanSequence)
            {
                ScanState = ScanUiState.Cancelled;
                ScanSummaryText = "The scan was cancelled before it could finish. No reliable conclusion about this PC can be drawn.";
                LastScanText = $"Stopped {AppFormat.Date(DateTime.Now)}";
                ScanElapsedText = _scanStopwatch is null ? "0s" : AppFormat.Duration(_scanStopwatch.Elapsed);
                HasScanOutcome = true;
                OnPropertyChanged(nameof(ScanStatusDetail));
            }
        }
        catch
        {
            if (sequence == _scanSequence)
            {
                ScanState = ScanUiState.Failed;
                ScanSummaryText = "The scan stopped because of an unexpected error. No conclusion about this PC can be drawn. You can try again or review Windows Security separately.";
                LastScanText = $"Stopped {AppFormat.Date(DateTime.Now)}";
                ScanElapsedText = _scanStopwatch is null ? "0s" : AppFormat.Duration(_scanStopwatch.Elapsed);
                HasScanOutcome = true;
                OnPropertyChanged(nameof(ScanStatusDetail));
            }
        }
        finally
        {
            _scanTimer.Stop();
            _scanStopwatch?.Stop();
            _pauseController?.Dispose();
            _pauseController = null;
            IsPaused = false;
            _scanCts?.Dispose();
            _scanCts = null;
        }

        if (outcome is not null && sequence == _scanSequence)
            LoadScanOutcome(outcome);

        if (sequence == _scanSequence && (ScanRobloxExecutables || IsParticipantMode))
        {
            AppendRobloxReferenceLimitation();
            AppendRobloxActivityFindings();
        }

        if (IsParticipantMode && sequence == _scanSequence)
            await SubmitParticipantReportAsync();

        StartScanCommand.RaiseCanExecuteChanged();
        RunDefenderScanCommand.RaiseCanExecuteChanged();
        PauseScanCommand.RaiseCanExecuteChanged();
        ResumeScanCommand.RaiseCanExecuteChanged();
        InstallUpdateCommand.RaiseCanExecuteChanged();

        if (IncludeWindowsSecurity)
            _ = RefreshSecurityAsync();

        if (_deferredUpdatePrompt && !IsBusy)
            await PromptForUpdateRestartAsync();
    }

    public string ScanConfigurationSummary
    {
        get => _scanConfigurationSummary;
        private set => SetProperty(ref _scanConfigurationSummary, value);
    }

    private void PauseScan()
    {
        if (!IsScanning || IsPaused) return;
        _pauseController?.Pause();
        IsPaused = true;
        ScanSummaryText = "Scan paused by you. Resume to continue. The current file operation may still finish before the scan stops.";
        OnPropertyChanged(nameof(ScanStatusDetail));
    }

    private void ResumeScan()
    {
        if (!IsScanning || !IsPaused) return;
        _pauseController?.Resume();
        IsPaused = false;
        ScanSummaryText = "Resuming the scan...";
        OnPropertyChanged(nameof(ScanStatusDetail));
    }

    public bool IsPaused
    {
        get => _isPaused;
        private set
        {
            if (!SetProperty(ref _isPaused, value)) return;
            OnPropertyChanged(nameof(ScanActivityActive));
            OnPropertyChanged(nameof(ScanStatusLabel));
            OnPropertyChanged(nameof(PcStatusLabel));
            OnPropertyChanged(nameof(PcStatusDetail));
            OnPropertyChanged(nameof(PcStatusTone));
            OnPropertyChanged(nameof(ScanStatusDetail));
            OnPropertyChanged(nameof(FindingsEmptyText));
            PauseScanCommand?.RaiseCanExecuteChanged();
            ResumeScanCommand?.RaiseCanExecuteChanged();
        }
    }

    public bool ScanActivityActive => IsScanning && !IsPaused;

    private void CancelScan()
    {
        if (!IsScanning) return;
        _pauseController?.Resume();
        _scanCts?.Cancel();
        ScanSummaryText = "Cancelling the scan and waiting for the current file operation to stop...";
        OnPropertyChanged(nameof(ScanStatusDetail));
    }
    private void ApplyProgress(ScanProgress progress)
    {
        FilesChecked = progress.FilesChecked;
        DirectoriesChecked = progress.DirectoriesChecked;
        InaccessibleCount = progress.InaccessibleCount;
        if (!string.IsNullOrWhiteSpace(progress.CurrentPath)) CurrentPath = progress.CurrentPath;
        ScanElapsedText = AppFormat.Duration(progress.Elapsed);
        _luaFilesChecked = progress.LuaFilesChecked;
        _reparsePointsSkipped = progress.ReparsePointsSkipped;
        _cloudFilesSkipped = progress.CloudFilesSkipped;
        OnPropertyChanged(nameof(LiveScanMetrics));
        OnPropertyChanged(nameof(LuaFilesCheckedText));
        OnPropertyChanged(nameof(ReparseSkippedText));
        OnPropertyChanged(nameof(CloudFilesSkippedText));
        OnPropertyChanged(nameof(JarFilesCheckedText));
    }

    public string LiveScanMetrics
        => $"{LuaFilesCheckedText} Lua files checked  |  {JarFilesCheckedText} JAR files seen  |  {ReparseSkippedText} reparse points skipped  |  {CloudFilesSkippedText} cloud placeholders skipped";

    public string LuaFilesCheckedText => AppFormat.Count(_luaFilesChecked);
    public string ReparseSkippedText => AppFormat.Count(_reparsePointsSkipped);
    public string CloudFilesSkippedText => AppFormat.Count(_cloudFilesSkipped);
    public string PeFilesCheckedText => AppFormat.Count(_peFilesChecked);
    public string HashChecksText => AppFormat.Count(_hashChecksPerformed);
    public string SignatureChecksText => AppFormat.Count(_signatureChecksPerformed);

    private void LoadScanOutcome(ScanOutcome outcome)
    {
        ScanState = outcome.Cancelled ? ScanUiState.Cancelled
            : outcome.Failed ? ScanUiState.Failed
            : ScanUiState.Completed;

        FilesChecked = outcome.FilesChecked;
        DirectoriesChecked = outcome.DirectoriesChecked;
        InaccessibleCount = outcome.InaccessibleTotal;
        CurrentPath = string.Empty;
        _luaFilesChecked = outcome.LuaFilesChecked;
        _peFilesChecked = outcome.PeFilesChecked;
        _jarFilesChecked = outcome.JarFilesChecked;
        _minecraftArchivesInspected = outcome.MinecraftArchivesInspected;
        _minecraftModsReviewed = outcome.MinecraftModsReviewed;
        _hashChecksPerformed = outcome.HashChecksPerformed;
        _signatureChecksPerformed = outcome.SignatureChecksPerformed;
        _reparsePointsSkipped = outcome.ReparsePointsSkipped;
        _cloudFilesSkipped = outcome.CloudFilesSkipped;
        FindingLimitReached = outcome.FindingLimitReached;
        InaccessibleTruncationNote = outcome.InaccessibleListTruncated
            ? $"The list below shows the first {AppFormat.Count(outcome.InaccessibleAreas.Count)} of {AppFormat.Count(outcome.InaccessibleTotal)} inaccessible items. The count is complete; the path list is capped for display."
            : string.Empty;
        ArchiveTruncationNote = outcome.ArchiveListTruncated
            ? $"The list shows the first {AppFormat.Count(outcome.ArchiveIssues.Count)} of {AppFormat.Count(outcome.ArchiveIssueTotal)} archives that could not be checked."
            : string.Empty;

        Findings.Clear();
        foreach (var finding in outcome.Findings
                     .OrderByDescending(f => f.Risk)
                     .ThenBy(f => f.Category)
                     .ThenBy(f => f.FileName, StringComparer.OrdinalIgnoreCase))
        {
            Findings.Add(finding);
        }

        InaccessibleAreas.Clear();
        foreach (var area in outcome.InaccessibleAreas) InaccessibleAreas.Add(area);
        ArchiveIssues.Clear();
        foreach (var issue in outcome.ArchiveIssues) ArchiveIssues.Add(issue);
        OnPropertyChanged(nameof(ArchiveIssueCountText));
        OnPropertyChanged(nameof(ArchiveTruncationNote));

        HasScanOutcome = true;
        ScanElapsedText = AppFormat.Duration(outcome.Duration);
        LastScanText = $"{(outcome.Cancelled ? "Stopped" : "Completed")} {AppFormat.Date(outcome.CompletedUtc)}  |  {AppFormat.Duration(outcome.Duration)}";
        ScannedAreasDisplay = string.Join("   |   ", outcome.Roots);
        var high = outcome.Findings.Count(f => f.Risk == RiskLevel.High);
        var medium = outcome.Findings.Count(f => f.Risk == RiskLevel.Medium);
        var low = outcome.Findings.Count - high - medium;
        var limitNote = outcome.FindingLimitReached
            ? " The finding display reached its configured limit; additional matches were not listed."
            : string.Empty;
        var inaccessibleNote = outcome.InaccessibleTotal > 0
            ? $" {AppFormat.Count(outcome.InaccessibleTotal)} file{(outcome.InaccessibleTotal == 1 ? "" : "s")} or folder{(outcome.InaccessibleTotal == 1 ? "" : "s")} could not be fully read."
            : " No inaccessible items were reported.";
        var hashNote = _indicators.HasKnownHashes
            ? $" {AppFormat.Count(outcome.HashChecksPerformed)} SHA-256 checks were performed."
            : " No known-hash list is configured in this build, so hash matching was not used.";
        var minecraftNote = outcome.JarFilesChecked > 0
            ? $" Minecraft: {AppFormat.Count(outcome.MinecraftArchivesInspected)} JAR archives inspected, {AppFormat.Count(outcome.MinecraftModsReviewed)} mod review items, {AppFormat.Count(outcome.KnownCheatCount)} known cheat indicator{(outcome.KnownCheatCount == 1 ? "" : "s")}."
            : string.Empty;
        var archiveNote = outcome.ArchiveIssueTotal > 0
            ? $" {AppFormat.Count(outcome.ArchiveIssueTotal)} archive{(outcome.ArchiveIssueTotal == 1 ? "" : "s")} could not be checked."
            : string.Empty;
        ScanSummaryText = outcome.Cancelled
            ? $"The scan was cancelled after checking {AppFormat.Count(outcome.FilesChecked)} files. Results are partial.{inaccessibleNote}{archiveNote}{limitNote}"
            : $"Checked {AppFormat.Count(outcome.FilesChecked)} files in {AppFormat.Duration(outcome.Duration)}. " +
              $"{high} high, {medium} medium, and {low} low or informational item{(outcome.Findings.Count == 1 ? "" : "s")} were flagged.{minecraftNote}{inaccessibleNote}{archiveNote}{limitNote}{hashNote} " +
              "This does not guarantee that the PC is clean.";

        AppendHistoryIfEnabled(outcome);
        RaiseScanCounters();
        OnPropertyChanged(nameof(LiveScanMetrics));
        OnPropertyChanged(nameof(LuaFilesCheckedText));
        OnPropertyChanged(nameof(PeFilesCheckedText));
        OnPropertyChanged(nameof(HashChecksText));
        OnPropertyChanged(nameof(SignatureChecksText));
        OnPropertyChanged(nameof(ReparseSkippedText));
        OnPropertyChanged(nameof(CloudFilesSkippedText));
        OnPropertyChanged(nameof(JarFilesCheckedText));
        OnPropertyChanged(nameof(MinecraftArchivesText));
        OnPropertyChanged(nameof(MinecraftModsReviewedText));
        OnPropertyChanged(nameof(MinecraftSummaryText));
        OnPropertyChanged(nameof(ArchiveIssueCountText));
        OnPropertyChanged(nameof(HasArchiveIssues));
        OnPropertyChanged(nameof(HasMinecraftScanData));
        OnPropertyChanged(nameof(ShowResults));
        CloseResultsCommand.RaiseCanExecuteChanged();
    }

    private void CloseResults()
    {
        if (!HasScanOutcome && Findings.Count == 0) return;
        var confirmed = MessageDialog.Show(Owner, "Close scan results",
            "This removes all findings, scan counts, and inaccessible-area details from this session. Nothing is saved, so these results cannot be reopened after closing them.",
            "Close results", "Keep results", warning: true);
        if (!confirmed) return;
        CloseResultsInternal();
        OnPropertyChanged(nameof(ScanStatusDetail));
    }

    private void CloseResultsInternal()
    {
        Findings.Clear();
        InaccessibleAreas.Clear();
        ArchiveIssues.Clear();
        InaccessibleTruncationNote = string.Empty;
        ArchiveTruncationNote = string.Empty;
        InaccessibleCount = 0;
        FilesChecked = 0;
        DirectoriesChecked = 0;
        FindingLimitReached = false;
        _peFilesChecked = 0;
        _luaFilesChecked = 0;
        _jarFilesChecked = 0;
        _minecraftArchivesInspected = 0;
        _minecraftModsReviewed = 0;
        _hashChecksPerformed = 0;
        _signatureChecksPerformed = 0;
        _reparsePointsSkipped = 0;
        _cloudFilesSkipped = 0;
        CurrentPath = string.Empty;
        ScanSummaryText = string.Empty;
        ScanElapsedText = "0s";
        LastScanText = string.Empty;
        ScannedAreasDisplay = string.Empty;
        ScanScopeDisplay = string.Empty;
        HasScanOutcome = false;
        if (!IsScanning) ScanState = ScanUiState.Idle;
        RaiseScanCounters();
        OnPropertyChanged(nameof(LiveScanMetrics));
        OnPropertyChanged(nameof(LuaFilesCheckedText));
        OnPropertyChanged(nameof(PeFilesCheckedText));
        OnPropertyChanged(nameof(HashChecksText));
        OnPropertyChanged(nameof(SignatureChecksText));
        OnPropertyChanged(nameof(ReparseSkippedText));
        OnPropertyChanged(nameof(CloudFilesSkippedText));
        OnPropertyChanged(nameof(JarFilesCheckedText));
        OnPropertyChanged(nameof(MinecraftArchivesText));
        OnPropertyChanged(nameof(MinecraftModsReviewedText));
        OnPropertyChanged(nameof(MinecraftSummaryText));
        OnPropertyChanged(nameof(ArchiveIssueCountText));
        OnPropertyChanged(nameof(HasArchiveIssues));
        OnPropertyChanged(nameof(HasMinecraftScanData));
        OnPropertyChanged(nameof(ShowResults));
    }

    public FindingFilterOption SelectedFilter
    {
        get => _selectedFilter;
        set
        {
            if (!SetProperty(ref _selectedFilter, value)) return;
            FindingsView.Refresh();
            OnPropertyChanged(nameof(HasVisibleFindings));
            OnPropertyChanged(nameof(FindingsEmptyText));
        }
    }

    public bool HasVisibleFindings => !FindingsView.IsEmpty;
    public string FindingsEmptyText => Findings.Count == 0
        ? (IsScanning ? "Findings will appear here as the scan proceeds." :
            HasScanOutcome ? "No items were flagged in this scan. This does not guarantee that the PC is clean." :
            "Run a scan to review files on this PC.")
        : "No findings match this filter.";

    private bool FilterFinding(object item)
    {
        if (item is not ScanFinding finding) return false;
        return SelectedFilter.Key switch
        {
            "roblox" => finding.Category is FindingCategory.ExecutorIndicator or FindingCategory.ScriptReview
                or FindingCategory.ClientIntegrity or FindingCategory.ProcessModule or FindingCategory.RobloxActivity,
            "known" => finding.ReportCategoryLabel == "Confirmed Indicator",
            "suspicious" => finding.ReportCategoryLabel == "Suspicious",
            "unknown" => finding.ReportCategoryLabel == "Warning",
            "integrity" => finding.Category is FindingCategory.ScanIntegrity or FindingCategory.UnableToCheck,
            "activity" => finding.Category == FindingCategory.RobloxActivity,
            "malware" => finding.Category == FindingCategory.MalwareIndicator,
            _ => true
        };
    }

    private static Window? Owner => Application.Current?.MainWindow;

    private void OpenFindingDetails(ScanFinding? finding)
    {
        if (finding is null) return;
        FindingDetailsWindow.Show(Owner, finding, EffectiveReduceMotion);
    }

    private void OpenFindingLocation(ScanFinding? finding)
    {
        if (finding is null) return;
        var confirmed = MessageDialog.Show(Owner, "Open File Location",
            "This opens File Explorer with the item selected. WTX PC CHECKER will not run, change, delete, or quarantine the file. Files can still be dangerous if you choose to open them yourself.",
            "Open File Location", "Cancel", warning: true);
        if (!confirmed) return;
        if (!WindowsIntegration.OpenFileLocation(finding.FullPath, out var error))
            MessageDialog.Show(Owner, "Location unavailable", error, "OK", null, warning: true);
    }

    private void OpenStartupLocation(StartupEntry? entry)
    {
        if (entry?.ExecutablePath is null)
        {
            MessageDialog.Show(Owner, "No executable path",
                "The startup command did not contain a path that WTX PC CHECKER could resolve. Review the command text in the security section.",
                "OK", null);
            return;
        }

        var confirmed = MessageDialog.Show(Owner, "Open File Location",
            "This opens File Explorer with the startup executable selected. WTX PC CHECKER will not run, change, delete, or quarantine the file.",
            "Open File Location", "Cancel", warning: entry.Risk >= RiskLevel.Medium);
        if (!confirmed) return;
        if (!WindowsIntegration.OpenFileLocation(entry.ExecutablePath, out var error))
            MessageDialog.Show(Owner, "Location unavailable", error, "OK", null, warning: true);
    }

    private void OpenProcessLocation(RunningProcessInfo? process)
    {
        if (process?.ExecutablePath is null)
        {
            MessageDialog.Show(Owner, "No executable path",
                "Windows did not expose a path for this process, usually because it is protected. WTX PC CHECKER does not inspect process memory.",
                "OK", null);
            return;
        }

        var confirmed = MessageDialog.Show(Owner, "Open File Location",
            "This opens File Explorer with the running executable selected. WTX PC CHECKER will not run, change, delete, or quarantine the file.",
            "Open File Location", "Cancel", warning: process.Risk >= RiskLevel.Medium);
        if (!confirmed) return;
        if (!WindowsIntegration.OpenFileLocation(process.ExecutablePath, out var error))
            MessageDialog.Show(Owner, "Location unavailable", error, "OK", null, warning: true);
    }
    private void AddDefenderDetectionFindings(DefenderScanResult result)
    {
        if (result.Detections.Count == 0) return;
        var added = 0;
        foreach (var detection in result.Detections)
        {
            foreach (var path in detection.Resources.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (Findings.Any(f => f.FullPath.Equals(path, StringComparison.OrdinalIgnoreCase) &&
                                      f.Classification == FindingClassification.MalwareDetectedByWindowsSecurity))
                    continue;

                FileInfo? info = null;
                try { info = new FileInfo(path); } catch { }
                SignatureInfo signature = SignatureInfo.NotChecked("Signature verification was not needed for this Defender detection.");
                if (FileRules.IsPeFile(path))
                {
                    signature = SignatureService.Verify(path);
                    _signatureChecksPerformed++;
                }

                string? hash = null;
                string? hashNote = null;
                var size = info?.Exists == true ? info.Length : 0;
                if (info?.Exists == true && size <= HashService.MaxHashBytes)
                {
                    var hashResult = HashService.TryComputeSha256(path, size, CancellationToken.None);
                    _hashChecksPerformed++;
                    if (hashResult.Success) hash = hashResult.Sha256;
                    else hashNote = hashResult.Note;
                }

                var modified = info?.Exists == true ? info.LastWriteTimeUtc : DateTime.UtcNow;
                Findings.Add(new ScanFinding
                {
                    FileName = Path.GetFileName(path),
                    FullPath = path,
                    FileType = FileRules.FileTypeLabel(path),
                    Explanation = "Windows Security recorded a malware detection for this file during the Defender scan. WTX PC CHECKER did not create the detection, execute the file, or remove or quarantine it. Open Windows Security for Defender's own threat details.",
                    DetectionMethod = "Windows Defender detection record queried read-only after the Defender scan.",
                    Limitations = "Defender's detection record may be delayed, may refer to a resource inside an archive, or may require elevation to display fully. WTX PC CHECKER does not verify Defender's verdict independently.",
                    Category = FindingCategory.SecurityObservation,
                    Classification = FindingClassification.MalwareDetectedByWindowsSecurity,
                    Confidence = ConfidenceLevel.High,
                    Evidence = $"Windows Defender recorded a detection for this resource (Threat ID {detection.ThreatId})" +
                               (detection.DetectedUtc is null ? "." : $" at {AppFormat.Date(detection.DetectedUtc.Value)}."),
                    Risk = RiskLevel.High,
                    SizeBytes = size,
                    ModifiedUtc = modified,
                    Signature = signature,
                    Sha256 = hash,
                    HashNote = hashNote,
                    MatchedRule = $"Windows Defender threat ID {detection.ThreatId}",
                    IsScriptFile = FileRules.IsLuaFile(path)
                });
                added++;
            }
        }

        if (added == 0) return;
        HasScanOutcome = true;
        if (!IsScanning) ScanState = ScanUiState.Completed;
        LastScanText = $"Windows Defender detection record | {AppFormat.Date(DateTime.Now)}";
        ScanSummaryText = $"{added} file{(added == 1 ? "" : "s")} were reported by Windows Defender as malware detections. Review them in Windows Security and in the findings below. This does not remove or quarantine anything.";
        RaiseScanCounters();
        OnPropertyChanged(nameof(HasVisibleFindings));
        OnPropertyChanged(nameof(ShowResults));
    }
    public bool IsDefenderScanning { get; private set; }
    public DefenderScanResult DefenderResult
    {
        get => _defenderResult;
        private set
        {
            if (!SetProperty(ref _defenderResult, value)) return;
            OnPropertyChanged(nameof(DefenderResultSummary));
            OnPropertyChanged(nameof(DefenderResultTone));
        }
    }
    public string DefenderResultSummary => DefenderResult.Summary;
    public string DefenderResultTone => DefenderResult.State switch
    {
        DefenderScanState.NoThreats => "Positive",
        DefenderScanState.ThreatsFound => "Warning",
        DefenderScanState.Failed or DefenderScanState.Cancelled => "Danger",
        DefenderScanState.Running => "Active",
        _ => "Neutral"
    };
    public string DefenderProgressText
    {
        get => _defenderProgressText;
        private set => SetProperty(ref _defenderProgressText, value);
    }

    private async Task RunDefenderScanAsync()
    {
        if (IsBusy) return;
        var localRoots = Drives.Where(d => d.IsSelected && d.DriveType != DriveType.Network)
            .Select(d => d.RootPath).ToList();
        if (localRoots.Count == 0)
        {
            MessageDialog.Show(Owner, "Select a local drive",
                "Windows Defender cannot scan a network location through this action. Select at least one fixed or removable local drive.",
                "OK", null, warning: true);
            return;
        }

        if (!PrivacyDialog.Show(Owner, EffectiveReduceMotion)) return;

        var confirmed = MessageDialog.Show(Owner, "Run a Windows Defender scan",
            "Windows Defender will use its own engine to scan the selected local drives. A full custom scan can take a long time. WTX PC CHECKER passes the no-remediation option for this custom scan, so Defender will report detections instead of applying actions. Windows real-time protection can still act according to your Windows settings. WTX PC CHECKER shows Defender's exit result, not a fabricated list of detections. Continue?",
            "Run Defender scan", "Cancel", warning: true);
        if (!confirmed) return;

        Navigate("scan");
        _defenderCts = new CancellationTokenSource();
        IsDefenderScanning = true;
        OnPropertyChanged(nameof(IsDefenderScanning));
        OnPropertyChanged(nameof(IsBusy));
        RaiseBusyCommands();
        _defenderStopwatch = Stopwatch.StartNew();
        _defenderTimer.Start();
        DefenderResult = new DefenderScanResult
        {
            State = DefenderScanState.Running,
            Summary = "Windows Defender is running a custom scan with remediation disabled. This can take a long time.",
            StartedUtc = DateTimeOffset.UtcNow
        };
        _defenderCurrentRoot = localRoots[0];
        DefenderProgressText = $"Windows Defender is scanning {_defenderCurrentRoot}  |  0s";

        var progress = new Progress<DefenderProgress>(value =>
        {
            if (!IsDefenderScanning) return;
            _defenderCurrentRoot = value.CurrentRoot;
            DefenderProgressText = $"Windows Defender is scanning {value.CurrentRoot} ({value.CurrentRootIndex} of {value.TotalRoots})  |  {AppFormat.Duration(value.Elapsed)}";
        });

        try
        {
            var result = await _defenderService.RunSelectedDrivesAsync(localRoots, progress, _defenderCts.Token);
            DefenderResult = result;
            if (result.State == DefenderScanState.ThreatsFound)
            {
                var open = MessageDialog.Show(Owner, "Windows Defender reported a result",
                    result.Summary + " Open Windows Security for Defender's own detection details.",
                    "Open Windows Security", "Close", warning: true);
                if (open) OpenWindowsSecurity();
            }
            else if (result.State == DefenderScanState.Failed || result.State == DefenderScanState.NotAvailable)
            {
                var open = MessageDialog.Show(Owner, "Windows Defender scan did not complete",
                    result.Summary, "Open Windows Security", "Close", warning: true);
                if (open) OpenWindowsSecurity();
            }
        }
        catch (OperationCanceledException)
        {
            DefenderResult = new DefenderScanResult
            {
                State = DefenderScanState.Cancelled,
                Summary = "The Windows Defender scan was cancelled. Its result is incomplete.",
                CompletedUtc = DateTimeOffset.UtcNow
            };
        }
        catch
        {
            DefenderResult = new DefenderScanResult
            {
                State = DefenderScanState.Failed,
                Summary = "Windows Defender could not be run. Open Windows Security to run a scan from there.",
                CompletedUtc = DateTimeOffset.UtcNow
            };
        }
        finally
        {
            _defenderTimer.Stop();
            _defenderStopwatch?.Stop();
            _defenderCts?.Dispose();
            _defenderCts = null;
            IsDefenderScanning = false;
            OnPropertyChanged(nameof(IsDefenderScanning));
            OnPropertyChanged(nameof(IsBusy));
            DefenderProgressText = string.Empty;
            RaiseBusyCommands();
            if (_deferredUpdatePrompt && !IsBusy) await PromptForUpdateRestartAsync();
        }
    }

    private void CancelDefenderScan()
    {
        if (!IsDefenderScanning) return;
        _defenderCts?.Cancel();
        DefenderProgressText = "Cancelling the Windows Defender scan...";
    }

    private void RaiseBusyCommands()
    {
        StartScanCommand.RaiseCanExecuteChanged();
        CancelScanCommand.RaiseCanExecuteChanged();
        RunDefenderScanCommand.RaiseCanExecuteChanged();
        CancelDefenderScanCommand.RaiseCanExecuteChanged();
        RefreshSecurityCommand.RaiseCanExecuteChanged();
        InstallUpdateCommand.RaiseCanExecuteChanged();
        RefreshDrivesCommand.RaiseCanExecuteChanged();
        SelectFixedDrivesCommand.RaiseCanExecuteChanged();
        ClearDriveSelectionCommand.RaiseCanExecuteChanged();
        CloseResultsCommand.RaiseCanExecuteChanged();
        ExportReportCommand.RaiseCanExecuteChanged();
    }

    public bool IsSecurityChecking => _isSecurityChecking;
    public SecurityOverview Security
    {
        get => _security;
        private set
        {
            if (!SetProperty(ref _security, value)) return;
            RaiseSecurityProperties();
        }
    }

    private void RaiseSecurityProperties()
    {
        OnPropertyChanged(nameof(WindowsStatusText));
        OnPropertyChanged(nameof(WindowsSupportText));
        OnPropertyChanged(nameof(DefenderStatusText));
        OnPropertyChanged(nameof(DefenderDetailText));
        OnPropertyChanged(nameof(FirewallStatusText));
        OnPropertyChanged(nameof(FirewallDetailText));
        OnPropertyChanged(nameof(UpdatesStatusText));
        OnPropertyChanged(nameof(UpdatesDetailText));
        OnPropertyChanged(nameof(SecurityCheckedText));
        OnPropertyChanged(nameof(SecurityStateLabel));
        OnPropertyChanged(nameof(SecurityTone));
        OnPropertyChanged(nameof(RegisteredAntivirusText));
        OnPropertyChanged(nameof(StartupEntries));
        OnPropertyChanged(nameof(HasStartupEntries));
        OnPropertyChanged(nameof(StartupSummaryText));
        OnPropertyChanged(nameof(StartupNote));
        OnPropertyChanged(nameof(Processes));
        OnPropertyChanged(nameof(ProcessSummaryText));
        OnPropertyChanged(nameof(ProcessNote));
        OnPropertyChanged(nameof(SecurityErrorText));
    }

    public string WindowsStatusText => $"{Security.WindowsDisplay}  |  {Security.WindowsBuildDisplay}";
    public string WindowsSupportText => Security.WindowsSupported
        ? "Windows 10 22H2 or Windows 11 is supported."
        : "This Windows version is older than the supported target. Some checks may be unavailable.";
    public string DefenderStatusText => Security.State is SecurityQueryState.NotChecked
        ? "Not checked yet"
        : Security.State is SecurityQueryState.Checking ? "Checking..." : Security.Defender.Summary;
    public string DefenderDetailText
    {
        get
        {
            if (Security.State is SecurityQueryState.NotChecked) return "Windows Defender status will appear after the check.";
            if (Security.State is SecurityQueryState.Checking) return "Reading status from Windows Security.";
            if (!Security.Defender.Available) return Security.Defender.Note;
            var parts = new List<string>();
            if (Security.Defender.SignatureVersion is not null) parts.Add($"Signature {Security.Defender.SignatureVersion}");
            if (Security.Defender.SignatureUpdated is not null) parts.Add($"Updated {AppFormat.Date(Security.Defender.SignatureUpdated.Value)}");
            if (Security.Defender.TamperProtectionEnabled == true) parts.Add("Tamper protection on");
            return parts.Count > 0 ? string.Join("  |  ", parts) : Security.Defender.Note;
        }
    }
    public string FirewallStatusText => Security.State is SecurityQueryState.NotChecked
        ? "Not checked yet"
        : Security.State is SecurityQueryState.Checking ? "Checking..." : Security.Firewall.Summary;
    public string FirewallDetailText => Security.State is SecurityQueryState.NotChecked
        ? "Windows Firewall status will appear after the check."
        : Security.State is SecurityQueryState.Checking
            ? "Reading status from Windows Firewall."
            : Security.Firewall.Available
                ? $"Domain: {OnOff(Security.Firewall.DomainEnabled)}  |  Private: {OnOff(Security.Firewall.PrivateEnabled)}  |  Public: {OnOff(Security.Firewall.PublicEnabled)}"
                : Security.Firewall.Note;
    public string UpdatesStatusText => Security.State is SecurityQueryState.NotChecked
        ? "Not checked yet"
        : Security.State is SecurityQueryState.Checking ? "Checking..." : Security.Updates.Summary;
    public string UpdatesDetailText => Security.State is SecurityQueryState.NotChecked
        ? "A Windows Update search will run separately from the file scan."
        : Security.State is SecurityQueryState.Checking
            ? "Searching for offered updates through Windows Update."
            : Security.Updates.Note;
    public string SecurityCheckedText => Security.State switch
    {
        SecurityQueryState.Checking => "Checking Windows security status...",
        SecurityQueryState.Available when Security.CheckedUtc is not null => $"Checked {AppFormat.Relative(Security.CheckedUtc)}",
        SecurityQueryState.Unavailable => "Security status is partially unavailable.",
        _ => "Security status has not been checked yet."
    };
    public string SecurityStateLabel => Security.State switch
    {
        SecurityQueryState.Checking => "Checking",
        SecurityQueryState.Available => "Checked",
        SecurityQueryState.Unavailable => "Limited",
        _ => "Not checked"
    };
    public string SecurityTone => Security.State switch
    {
        SecurityQueryState.Checking => "Active",
        SecurityQueryState.Available => "Neutral",
        SecurityQueryState.Unavailable => "Warning",
        _ => "Neutral"
    };
    public string RegisteredAntivirusText => Security.State is SecurityQueryState.NotChecked
        ? "Antivirus registration will appear after the check."
        : Security.State is SecurityQueryState.Checking
            ? "Reading registered antivirus products..."
            : Security.RegisteredAntivirus.Count == 0
                ? "No antivirus product was listed by Windows Security."
                : $"Registered with Windows Security: {string.Join(", ", Security.RegisteredAntivirus)}";
    public IReadOnlyList<StartupEntry> StartupEntries => Security.StartupEntries;
    public bool HasStartupEntries => Security.StartupEntries.Count > 0;
    public string StartupSummaryText => Security.StartupEntryCount == 0
        ? "No startup entries were found in the locations checked."
        : $"{Security.StartupEntryCount} startup entr{(Security.StartupEntryCount == 1 ? "y" : "ies")} found in the locations checked." +
          (Security.StartupListTruncated ? " The list is capped at 50 entries." : "");
    public string StartupNote => Security.StartupNote;
    public IReadOnlyList<RunningProcessInfo> Processes => Security.Processes;
    public string ProcessSummaryText => Security.ProcessCount == 0
        ? "No running-process snapshot is available."
        : $"{AppFormat.Count(Security.ProcessCount)} processes visible; {AppFormat.Count(Security.Processes.Count(p => p.Risk >= RiskLevel.Medium))} need review." +
          (Security.ProcessListTruncated ? " The displayed list is capped." : "");
    public string ProcessNote => Security.ProcessNote;
    public string SecurityErrorText => Security.ErrorEnglish ?? string.Empty;

    private static string OnOff(bool? value) => value switch
    {
        true => "On",
        false => "Off",
        _ => "Unknown"
    };

    public async Task RefreshSecurityAsync()
    {
        if (_isSecurityChecking) return;
        _securityCts?.Cancel();
        _securityCts?.Dispose();
        _securityCts = new CancellationTokenSource();
        var token = _securityCts.Token;
        _isSecurityChecking = true;
        OnPropertyChanged(nameof(IsSecurityChecking));
        Security.State = SecurityQueryState.Checking;
        RaiseSecurityProperties();
        RefreshSecurityCommand.RaiseCanExecuteChanged();
        try
        {
            var result = await _securityService.GetOverviewAsync(token);
            if (!token.IsCancellationRequested)
            {
                Security = result;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
            if (!token.IsCancellationRequested)
            {
                Security.State = SecurityQueryState.Unavailable;
                Security.ErrorEnglish = "Windows security information could not be read. Some checks may be unavailable on this PC.";
                RaiseSecurityProperties();
            }
        }
        finally
        {
            _isSecurityChecking = false;
            OnPropertyChanged(nameof(IsSecurityChecking));
            RaiseSecurityProperties();
            RefreshSecurityCommand.RaiseCanExecuteChanged();
        }
    }

    private void OpenWindowsSecurity()
    {
        if (!WindowsIntegration.OpenWindowsSecurity(out var error))
            MessageDialog.Show(Owner, "Windows Security unavailable", error, "OK", null, warning: true);
    }

    private void OpenWindowsUpdate()
    {
        if (!WindowsIntegration.OpenWindowsUpdate(out var error))
            MessageDialog.Show(Owner, "Windows Update unavailable", error, "OK", null, warning: true);
    }

    private void OpenLocalDataFolder()
    {
        if (!WindowsIntegration.OpenLocalDataFolder(out var error))
            MessageDialog.Show(Owner, "Settings folder unavailable", error, "OK", null, warning: true);
    }

    public string SettingsPathDisplay => AppPaths.SettingsFile;
    public string DataDirectoryDisplay => AppPaths.LocalDataDirectory;

    public bool AutomaticUpdates
    {
        get => Settings.AutomaticUpdates;
        set
        {
            if (Settings.AutomaticUpdates == value) return;
            Settings.AutomaticUpdates = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(AutomaticUpdatesText));
            SaveSettings();
            ConfigureUpdateTimer();
            if (!value)
            {
                _updateCts?.Cancel();
                if (CanInstallUpdate)
                    SetUpdate(UpdateState.ReadyToInstall, $"Update {_pendingVersion} is verified and ready. You can restart and install it now.", _pendingVersion);
                else
                    SetUpdate(UpdateState.Disabled, "Automatic updates are off. You can still check for updates manually.");
            }
            else
            {
                if (!_updateConfiguration.IsConfigured)
                    SetUpdate(UpdateState.NotConfigured, UpdateConfigurationMessage());
                else if (!_updateBusy)
                    _ = CheckForUpdatesAsync(automatic: true);
            }
        }
    }

    public string AutomaticUpdatesText => AutomaticUpdates ? "On" : "Off";

    public bool ReduceMotion
    {
        get => Settings.ReduceMotion;
        set
        {
            if (Settings.ReduceMotion == value) return;
            Settings.ReduceMotion = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(EffectiveReduceMotion));
            OnPropertyChanged(nameof(ReduceMotionDetail));
            SaveSettings();
        }
    }

    public bool ScanHistoryEnabled
    {
        get => Settings.ScanHistoryEnabled;
        set
        {
            if (Settings.ScanHistoryEnabled == value) return;
            Settings.ScanHistoryEnabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ScanHistoryDetail));
            SaveSettings();
        }
    }

    public string ScanHistoryDetail => Settings.ScanHistoryEnabled
        ? "Session history is on. A summary (time, counts, coverage, categories) is written locally to your app data folder. File names, paths, hashes, and finding details are never written to history."
        : "Scan history is off by default. Nothing is saved. You can still export a full local report manually.";

    private static string ScanHistoryPath => Path.Combine(AppPaths.LocalDataDirectory, "scan-history.json");

    private void AppendHistoryIfEnabled(ScanOutcome outcome)
    {
        if (!Settings.ScanHistoryEnabled) return;
        try
        {
            Directory.CreateDirectory(AppPaths.LocalDataDirectory);
            List<ScanHistoryEntry> entries;
            if (File.Exists(ScanHistoryPath))
            {
                try
                {
                    entries = System.Text.Json.JsonSerializer.Deserialize<List<ScanHistoryEntry>>(
                        File.ReadAllText(ScanHistoryPath)) ?? [];
                }
                catch { entries = []; }
            }
            else
            {
                entries = [];
            }

            entries.Add(new ScanHistoryEntry
            {
                CompletedUtc = outcome.CompletedUtc,
                CoverageStatus = outcome.Cancelled || outcome.Failed ? "Incomplete" : "Completed",
                Categories = ScanConfigurationSummary,
                RootCount = outcome.Roots.Count,
                FilesChecked = outcome.FilesChecked,
                FindingCount = outcome.Findings.Count,
                HighCount = outcome.Findings.Count(f => f.Risk == RiskLevel.High),
                MediumCount = outcome.Findings.Count(f => f.Risk == RiskLevel.Medium),
                InaccessibleCount = outcome.InaccessibleTotal,
                DurationSeconds = Math.Round(outcome.Duration.TotalSeconds, 1)
            });

            if (entries.Count > 100) entries = entries.TakeLast(100).ToList();
            File.WriteAllText(ScanHistoryPath,
                System.Text.Json.JsonSerializer.Serialize(entries, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // History is best-effort and never affects the scan result.
        }
    }

    public bool EffectiveReduceMotion => Settings.ReduceMotion || !SystemParameters.ClientAreaAnimation;
    public string ReduceMotionDetail => Settings.ReduceMotion
        ? "Reduced motion is on. Scan-line and page animations are disabled."
        : SystemParameters.ClientAreaAnimation
            ? "Short fades and scan activity may be shown. Windows animations are enabled."
            : "Windows reports that animations are disabled, so WTX PC CHECKER is already reducing motion.";

    public int UpdateIntervalHours
    {
        get => Settings.UpdateIntervalHours;
        set
        {
            if (Settings.UpdateIntervalHours == value) return;
            Settings.UpdateIntervalHours = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Interval1));
            OnPropertyChanged(nameof(Interval6));
            OnPropertyChanged(nameof(Interval12));
            OnPropertyChanged(nameof(Interval24));
            SaveSettings();
            ConfigureUpdateTimer();
        }
    }

    public bool Interval1 { get => UpdateIntervalHours == 1; set { if (value) UpdateIntervalHours = 1; } }
    public bool Interval6 { get => UpdateIntervalHours == 6; set { if (value) UpdateIntervalHours = 6; } }
    public bool Interval12 { get => UpdateIntervalHours == 12; set { if (value) UpdateIntervalHours = 12; } }
    public bool Interval24 { get => UpdateIntervalHours == 24; set { if (value) UpdateIntervalHours = 24; } }

    private void SetUpdateInterval(string? hours)
    {
        if (int.TryParse(hours, out var value) && value is 1 or 6 or 12 or 24)
            UpdateIntervalHours = value;
    }

    private void ConfigureUpdateTimer()
    {
        _updateTimer.Stop();
        if (!Settings.AutomaticUpdates || !_updateConfiguration.IsConfigured) return;
        _updateTimer.Interval = TimeSpan.FromHours(Math.Clamp(Settings.UpdateIntervalHours, 1, 24));
        _updateTimer.Start();
    }

    private void SaveSettings()
    {
        if (!_settingsService.TrySave(Settings))
        {
            AddNotice("Preferences could not be saved. Changes will apply for this session only. No scan data is stored either way.");
        }
    }

    public UpdateSnapshot Update
    {
        get => _update;
        private set
        {
            if (!SetProperty(ref _update, value)) return;
            OnPropertyChanged(nameof(UpdateMessage));
            OnPropertyChanged(nameof(UpdateStateLabel));
            OnPropertyChanged(nameof(UpdateTone));
            OnPropertyChanged(nameof(UpdateProgressPercent));
            OnPropertyChanged(nameof(UpdateProgressText));
            OnPropertyChanged(nameof(UpdateProgressIsIndeterminate));
            OnPropertyChanged(nameof(UpdateShowProgress));
            OnPropertyChanged(nameof(UpdateLatestVersionText));
            OnPropertyChanged(nameof(LastUpdateCheckText));
            OnPropertyChanged(nameof(CanInstallUpdate));
            OnPropertyChanged(nameof(IsUpdateBusy));
            OnPropertyChanged(nameof(UpdateButtonLabel));
            InstallUpdateCommand?.RaiseCanExecuteChanged();
            CheckUpdatesCommand?.RaiseCanExecuteChanged();
        }
    }

    public string UpdateMessage => Update.Message;
    public string UpdateStateLabel => Update.State switch
    {
        UpdateState.NotConfigured => "Not configured",
        UpdateState.Disabled => "Off",
        UpdateState.Checking => "Checking...",
        UpdateState.UpToDate => "Up to date",
        UpdateState.Downloading => "Downloading...",
        UpdateState.ReadyToInstall => "Update ready",
        UpdateState.Failed => "Update failed",
        UpdateState.Applying => "Installing...",
        _ => "Not checked"
    };
    public string UpdateTone => Update.State switch
    {
        UpdateState.UpToDate => "Positive",
        UpdateState.ReadyToInstall => "Warning",
        UpdateState.Failed => "Danger",
        UpdateState.NotConfigured => "Warning",
        UpdateState.Checking or UpdateState.Downloading or UpdateState.Applying => "Active",
        _ => "Neutral"
    };
    public bool IsUpdateBusy => _updateBusy;
    public double UpdateProgressPercent => Update.ProgressPercent ?? 0;
    public bool UpdateProgressIsIndeterminate => Update.ProgressPercent is null;
    public bool UpdateShowProgress => Update.State == UpdateState.Downloading && Update.ProgressPercent is not null;
    public string UpdateProgressText
    {
        get
        {
            if (Update.State != UpdateState.Downloading) return string.Empty;
            if (Update.TotalBytes is > 0)
                return $"{AppFormat.Bytes(Update.BytesReceived)} of {AppFormat.Bytes(Update.TotalBytes.Value)}";
            return Update.BytesReceived > 0 ? $"{AppFormat.Bytes(Update.BytesReceived)} downloaded" : string.Empty;
        }
    }
    public string UpdateLatestVersionText => Update.LatestVersion is null ? string.Empty : $"Version {Update.LatestVersion}";
    public string LastUpdateCheckText => Update.CheckedUtc is null
        ? "Last check: never"
        : $"Last check: {AppFormat.Relative(Update.CheckedUtc)}";
    public bool CanInstallUpdate => _pendingStagedPath is not null && Update.State == UpdateState.ReadyToInstall;
    public string UpdateButtonLabel => CanInstallUpdate ? "Restart and install" : "Check for updates";
    public string UpdateSourceDisplay => _updateConfiguration.IsConfigured ? _updateConfiguration.ManifestUrl : "Not configured (placeholder)";
    public string UpdateSignerDisplay => _updateConfiguration.IsConfigured
        ? _updateConfiguration.ExpectedThumbprint
        : "Not configured (placeholder)";
    public string UpdateConfigurationStatus
    {
        get
        {
            _updateConfiguration.Validate(out var reason);
            return _updateConfiguration.IsConfigured
                ? "Update source and publisher pin are configured. Updates are verified by HTTPS, SHA-256, and Authenticode with a pinned certificate."
                : reason;
        }
    }
    public string UpdateConfigurationTone => _updateConfiguration.IsConfigured ? "Positive" : "Warning";

    private void ApplyInitialUpdate(UpdateCheckOutcome? outcome)
    {
        if (outcome is not null)
        {
            if (outcome.NotConfigured)
            {
                SetUpdate(UpdateState.NotConfigured, outcome.Message);
                return;
            }
            Settings.LastUpdateCheckUtc = DateTimeOffset.UtcNow;
            SaveSettings();
            if (outcome.UpdateAvailable && string.IsNullOrWhiteSpace(outcome.StagedExePath) && outcome.Manifest is not null)
            {
                _startupDownloadManifest = outcome.Manifest;
                SetUpdate(UpdateState.Checking,
                    $"Update {outcome.Manifest.Version} is available. The verified download will start after the app opens.",
                    outcome.Manifest.Version, DateTimeOffset.UtcNow);
                return;
            }
            if (outcome.UpdateAvailable)
            {
                _pendingStagedPath = outcome.StagedExePath;
                _pendingSha256 = outcome.StagedSha256;
                _pendingVersion = outcome.Manifest?.Version;
                _pendingReleaseNotes = outcome.Manifest?.ReleaseNotes;
                SetUpdate(UpdateState.ReadyToInstall,
                    $"Update {_pendingVersion} was downloaded and its publisher signature was verified. Restart to install it.",
                    _pendingVersion, DateTimeOffset.UtcNow, 100);
                _deferredUpdatePrompt = true;
                return;
            }
            if (outcome.Succeeded)
            {
                SetUpdate(UpdateState.UpToDate, outcome.Message, outcome.Manifest?.Version,
                    DateTimeOffset.UtcNow, 100);
                return;
            }
            SetUpdate(UpdateState.Failed, outcome.Message, null, DateTimeOffset.UtcNow);
            return;
        }

        RefreshUpdateConfigurationState();
    }

    private void RefreshUpdateConfigurationState()
    {
        if (!_updateConfiguration.IsConfigured)
            SetUpdate(UpdateState.NotConfigured, UpdateConfigurationMessage());
        else if (!AutomaticUpdates)
            SetUpdate(UpdateState.Disabled, "Automatic updates are off. You can still check for updates manually.");
        else
            SetUpdate(UpdateState.Idle, "Updates have not been checked in this session yet.");
    }

    private string UpdateConfigurationMessage()
    {
        _updateConfiguration.Validate(out var reason);
        return $"Automatic updates are not configured in this build. {reason} The app will continue to work offline.";
    }

    private void SetUpdate(UpdateState state, string message, string? latestVersion = null,
        DateTimeOffset? checkedUtc = null, double? percent = null)
    {
        Update = new UpdateSnapshot
        {
            State = state,
            Message = message,
            LatestVersion = latestVersion,
            CheckedUtc = checkedUtc ?? Update.CheckedUtc,
            ProgressPercent = percent,
            BytesReceived = Update.BytesReceived,
            TotalBytes = Update.TotalBytes,
            ReleaseNotes = Update.ReleaseNotes
        };
    }

    public async Task HandleStartupAsync()
    {
        _ = RefreshSecurityAsync();
        if (_startupDownloadManifest is not null)
        {
            var manifest = _startupDownloadManifest;
            _startupDownloadManifest = null;
            await DownloadPendingManifestAsync(manifest);
        }
        if (_deferredUpdatePrompt && CanInstallUpdate)
            await PromptForUpdateRestartAsync();
    }

    private async Task DownloadPendingManifestAsync(UpdateManifest manifest)
    {
        if (_updateBusy) return;
        _updateBusy = true;
        OnPropertyChanged(nameof(IsUpdateBusy));
        CheckUpdatesCommand.RaiseCanExecuteChanged();
        SetUpdate(UpdateState.Downloading, $"Downloading update {manifest.Version}...", manifest.Version);
        _updateCts?.Dispose();
        _updateCts = new CancellationTokenSource();
        var token = _updateCts.Token;
        var progress = new Progress<UpdateProgress>(value =>
        {
            if (token.IsCancellationRequested) return;
            Update = new UpdateSnapshot
            {
                State = UpdateState.Downloading,
                Message = value.Status,
                LatestVersion = manifest.Version,
                ProgressPercent = value.Percent,
                BytesReceived = value.BytesReceived,
                TotalBytes = value.TotalBytes,
                CheckedUtc = Update.CheckedUtc,
                ReleaseNotes = manifest.ReleaseNotes
            };
        });
        try
        {
            var outcome = await _updateService.DownloadAndStageAsync(manifest, progress, token);
            Settings.LastUpdateCheckUtc = DateTimeOffset.UtcNow;
            SaveSettings();
            if (outcome.UpdateAvailable)
            {
                _pendingStagedPath = outcome.StagedExePath;
                _pendingSha256 = outcome.StagedSha256;
                _pendingVersion = outcome.Manifest?.Version ?? manifest.Version;
                _pendingReleaseNotes = outcome.Manifest?.ReleaseNotes ?? manifest.ReleaseNotes;
                SetUpdate(UpdateState.ReadyToInstall,
                    $"Update {_pendingVersion} was downloaded and its publisher signature was verified.",
                    _pendingVersion, DateTimeOffset.UtcNow, 100);
                OnPropertyChanged(nameof(CanInstallUpdate));
                InstallUpdateCommand.RaiseCanExecuteChanged();
                _deferredUpdatePrompt = true;
            }
            else
            {
                SetUpdate(UpdateState.Failed, outcome.Message);
            }
        }
        catch (OperationCanceledException)
        {
            if (!_disposed) SetUpdate(UpdateState.Idle, "The update download was cancelled. The app remains usable offline.");
        }
        catch
        {
            SetUpdate(UpdateState.Failed, "The update download failed. The app remains usable offline.");
        }
        finally
        {
            _updateBusy = false;
            OnPropertyChanged(nameof(IsUpdateBusy));
            CheckUpdatesCommand.RaiseCanExecuteChanged();
            InstallUpdateCommand.RaiseCanExecuteChanged();
            _updateCts?.Dispose();
            _updateCts = null;
        }
    }

    private async Task CheckForUpdatesAsync(bool automatic)
    {
        if (_updateBusy || CanInstallUpdate) return;
        if (!_updateConfiguration.IsConfigured)
        {
            SetUpdate(UpdateState.NotConfigured, UpdateConfigurationMessage());
            return;
        }

        _updateBusy = true;
        OnPropertyChanged(nameof(IsUpdateBusy));
        CheckUpdatesCommand.RaiseCanExecuteChanged();
        SetUpdate(UpdateState.Checking, automatic
            ? "Checking for updates automatically..."
            : "Checking for updates...");
        _updateCts?.Dispose();
        _updateCts = new CancellationTokenSource();
        var token = _updateCts.Token;
        var checkStarted = DateTimeOffset.UtcNow;
        var progress = new Progress<UpdateProgress>(value =>
        {
            if (token.IsCancellationRequested) return;
            Update = new UpdateSnapshot
            {
                State = value.Percent is null && value.BytesReceived == 0 ? UpdateState.Checking : UpdateState.Downloading,
                Message = value.Status,
                LatestVersion = Update.LatestVersion,
                ProgressPercent = value.Percent,
                BytesReceived = value.BytesReceived,
                TotalBytes = value.TotalBytes,
                CheckedUtc = Update.CheckedUtc,
                ReleaseNotes = Update.ReleaseNotes
            };
        });

        try
        {
            var outcome = await _updateService.CheckAndStageAsync(progress, token);
            Settings.LastUpdateCheckUtc = DateTimeOffset.UtcNow;
            SaveSettings();
            if (outcome.NotConfigured)
            {
                SetUpdate(UpdateState.NotConfigured, outcome.Message, null, checkStarted);
            }
            else if (outcome.UpdateAvailable)
            {
                _pendingStagedPath = outcome.StagedExePath;
                _pendingSha256 = outcome.StagedSha256;
                _pendingVersion = outcome.Manifest?.Version;
                _pendingReleaseNotes = outcome.Manifest?.ReleaseNotes;
                SetUpdate(UpdateState.ReadyToInstall,
                    $"Update {_pendingVersion} was downloaded and its publisher signature was verified.",
                    _pendingVersion, checkStarted, 100);
                await PromptForUpdateRestartAsync();
            }
            else if (outcome.Succeeded)
            {
                SetUpdate(UpdateState.UpToDate, outcome.Message, outcome.Manifest?.Version, checkStarted, 100);
            }
            else
            {
                SetUpdate(UpdateState.Failed, outcome.Message, null, checkStarted);
            }
        }
        catch (OperationCanceledException)
        {
            if (!_disposed)
                SetUpdate(UpdateState.Idle, "The update check was cancelled. The app remains usable offline.");
        }
        catch
        {
            SetUpdate(UpdateState.Failed, "The update check failed. The app remains usable offline.", null, checkStarted);
        }
        finally
        {
            _updateBusy = false;
            OnPropertyChanged(nameof(IsUpdateBusy));
            CheckUpdatesCommand.RaiseCanExecuteChanged();
            InstallUpdateCommand.RaiseCanExecuteChanged();
            _updateCts?.Dispose();
            _updateCts = null;
        }
    }

    private async Task PromptForUpdateRestartAsync()
    {
        if (!CanInstallUpdate)
        {
            _deferredUpdatePrompt = false;
            return;
        }
        if (IsBusy)
        {
            _deferredUpdatePrompt = true;
            return;
        }
        _deferredUpdatePrompt = false;
        var confirmed = UpdateRestartDialog.Show(Owner, _pendingVersion ?? "new version", _pendingReleaseNotes, EffectiveReduceMotion);
        if (confirmed)
        {
            await ApplyStagedUpdateAsync();
        }
        else
        {
            UpdateService.CleanupStaging(_pendingStagedPath);
            _pendingStagedPath = null;
            _pendingSha256 = null;
            _pendingVersion = null;
            _pendingReleaseNotes = null;
            SetUpdate(UpdateState.Idle, "The verified update was not installed. You can check for updates again later.");
            OnPropertyChanged(nameof(CanInstallUpdate));
            InstallUpdateCommand.RaiseCanExecuteChanged();
        }
    }

    private async Task InstallPendingUpdateAsync()
    {
        if (!CanInstallUpdate || _pendingStagedPath is null || _pendingSha256 is null) return;
        if (IsBusy)
        {
            _deferredUpdatePrompt = true;
            return;
        }

        var confirmed = UpdateRestartDialog.Show(Owner, _pendingVersion ?? "new version", _pendingReleaseNotes, EffectiveReduceMotion);
        if (!confirmed) return;
        await ApplyStagedUpdateAsync();
    }

    private async Task ApplyStagedUpdateAsync()
    {
        if (!CanInstallUpdate || _pendingStagedPath is null || _pendingSha256 is null) return;
        SetUpdate(UpdateState.Applying, "Preparing to restart and install the verified update...", _pendingVersion);
        var (started, error) = await _updateApplyService.StartApplyAsync(
            _pendingStagedPath, _pendingSha256, _pendingVersion ?? "unknown", CancellationToken.None);
        if (!started)
        {
            SetUpdate(UpdateState.Failed, error);
            MessageDialog.Show(Owner, "Update could not start", error, "OK", null, warning: true);
            return;
        }

        Application.Current.Shutdown();
    }

    private void SystemParameters_StaticPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation))
        {
            OnPropertyChanged(nameof(EffectiveReduceMotion));
            OnPropertyChanged(nameof(ReduceMotionDetail));
        }
    }

    private RobloxProcessInspectionResult _inspection = new();
    private RobloxProcessCandidate? _selectedRobloxProcess;
    private bool _isInspecting;
    private CancellationTokenSource? _inspectCts;
    private string _moduleFilter = string.Empty;

    public bool IsInspecting => _isInspecting;
    public bool HasRobloxProcesses => RobloxProcesses.Count > 0;
    public string RobloxProcessCountText => RobloxProcesses.Count == 0
        ? "No Roblox client process was found."
        : $"{RobloxProcesses.Count} Roblox-related process{(RobloxProcesses.Count == 1 ? "" : "es")} found.";

    public RobloxProcessCandidate? SelectedRobloxProcess
    {
        get => _selectedRobloxProcess;
        set
        {
            if (!SetProperty(ref _selectedRobloxProcess, value)) return;
            OnPropertyChanged(nameof(SelectedProcessIdentity));
            OnPropertyChanged(nameof(SelectedProcessDetails));
            OnPropertyChanged(nameof(CanInspectProcess));
            InspectRobloxProcessCommand?.RaiseCanExecuteChanged();
        }
    }

    public bool CanInspectProcess => SelectedRobloxProcess is not null && !IsInspecting;
    public string SelectedProcessIdentity => SelectedRobloxProcess is null
        ? "No process selected."
        : $"{SelectedRobloxProcess.IdentityDisplay}  |  PID {SelectedRobloxProcess.ProcessId}";
    public string SelectedProcessDetails => SelectedRobloxProcess is null
        ? "Select a detected process to review its executable path, publisher, and start time."
        : $"{SelectedRobloxProcess.PathDisplay}  |  Publisher: {SelectedRobloxProcess.PublisherDisplay}  |  Started: {SelectedRobloxProcess.StartTimeDisplay}";

    public string ModuleFilter
    {
        get => _moduleFilter;
        set
        {
            if (!SetProperty(ref _moduleFilter, value)) return;
            RobloxModulesView?.Refresh();
            OnPropertyChanged(nameof(RobloxModuleCountText));
        }
    }

    public bool HasInspectionResult => _inspection.State is not InspectorState.Idle;
    public string InspectionStateLabel => _inspection.State switch
    {
        InspectorState.Running => "Inspecting",
        InspectorState.Completed => "Complete",
        InspectorState.Incomplete => "Incomplete",
        InspectorState.Failed => "Failed",
        InspectorState.Unavailable => "Unavailable",
        _ => "Not inspected"
    };
    public string InspectionTone => _inspection.State switch
    {
        InspectorState.Completed => "Positive",
        InspectorState.Incomplete => "Warning",
        InspectorState.Failed or InspectorState.Unavailable => "Danger",
        InspectorState.Running => "Active",
        _ => "Neutral"
    };
    public string InspectionMessage => string.IsNullOrWhiteSpace(_inspection.Message)
        ? "Process inspection is read-only. Enumerates module names and paths only; never reads memory, injects code, or interferes with Roblox."
        : _inspection.Message;
    public string RobloxModuleCountText => $"{RobloxModules.Count} module{(RobloxModules.Count == 1 ? "" : "s")} listed";
    public string InspectionChangeText
    {
        get
        {
            if (_inspection.State is InspectorState.Idle) return string.Empty;
            if (_inspection.ModulesAddedDuringInspection.Count == 0 && _inspection.ModulesRemovedDuringInspection.Count == 0)
                return $"Module inventory stable ({_inspection.ModuleCountAtStart} at start, {_inspection.ModuleCountAtEnd} at end).";
            var parts = new List<string>();
            if (_inspection.ModulesAddedDuringInspection.Count > 0)
                parts.Add($"{_inspection.ModulesAddedDuringInspection.Count} module(s) appeared");
            if (_inspection.ModulesRemovedDuringInspection.Count > 0)
                parts.Add($"{_inspection.ModulesRemovedDuringInspection.Count} module(s) disappeared");
            return "Inventory changed during inspection: " + string.Join(", ", parts) + ". Changes are review items, not proof of injection.";
        }
    }
    public string InspectionAccessNote => _inspection.AccessDenied
        ? "Windows denied access to part of this process. WTX PC CHECKER does not elevate privileges or bypass access controls."
        : "Ordinary module enumeration may not reveal every possible form of injected code. No memory was read.";

    private void RefreshRobloxProcesses()
    {
        RobloxProcesses.Clear();
        foreach (var candidate in RobloxProcessInspector.FindCandidates())
            RobloxProcesses.Add(candidate);
        if (SelectedRobloxProcess is not null && !RobloxProcesses.Contains(SelectedRobloxProcess))
            SelectedRobloxProcess = null;
        SelectedRobloxProcess ??= RobloxProcesses.FirstOrDefault(p => p.LooksOfficial) ?? RobloxProcesses.FirstOrDefault();
        OnPropertyChanged(nameof(HasRobloxProcesses));
        OnPropertyChanged(nameof(RobloxProcessCountText));
        OnPropertyChanged(nameof(SelectedProcessIdentity));
        OnPropertyChanged(nameof(SelectedProcessDetails));
        InspectRobloxProcessCommand?.RaiseCanExecuteChanged();
    }

    private async Task InspectRobloxProcessAsync()
    {
        if (SelectedRobloxProcess is null || IsInspecting) return;
        var candidate = SelectedRobloxProcess;
        _isInspecting = true;
        OnPropertyChanged(nameof(IsInspecting));
        OnPropertyChanged(nameof(CanInspectProcess));
        InspectRobloxProcessCommand?.RaiseCanExecuteChanged();
        RefreshRobloxProcessesCommand?.RaiseCanExecuteChanged();
        CancelInspectionCommand?.RaiseCanExecuteChanged();
        RobloxModules.Clear();
        _inspection = new RobloxProcessInspectionResult
        {
            State = InspectorState.Running,
            Message = "Enumerating the selected Roblox process modules read-only...",
            Process = candidate,
            StartedUtc = DateTimeOffset.UtcNow
        };
        OnPropertyChanged(nameof(InspectionStateLabel));
        OnPropertyChanged(nameof(InspectionTone));
        OnPropertyChanged(nameof(InspectionMessage));
        OnPropertyChanged(nameof(HasInspectionResult));

        _inspectCts = new CancellationTokenSource();
        try
        {
            var result = await Task.Run(
                () => RobloxProcessInspector.Inspect(candidate, _inspectCts.Token),
                _inspectCts.Token);
            _inspection = result;
            RobloxModules.Clear();
            foreach (var module in result.Modules.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase))
                RobloxModules.Add(module);
        }
        catch (OperationCanceledException)
        {
            _inspection = new RobloxProcessInspectionResult
            {
                State = InspectorState.Incomplete,
                Message = "The process inspection was cancelled. Results are incomplete.",
                Process = candidate,
                CompletedUtc = DateTimeOffset.UtcNow
            };
        }
        catch
        {
            _inspection = new RobloxProcessInspectionResult
            {
                State = InspectorState.Failed,
                Message = "The process inspection failed unexpectedly. No conclusion is drawn.",
                Process = candidate,
                CompletedUtc = DateTimeOffset.UtcNow
            };
        }
        finally
        {
            _inspectCts?.Dispose();
            _inspectCts = null;
            _isInspecting = false;
            OnPropertyChanged(nameof(IsInspecting));
            OnPropertyChanged(nameof(CanInspectProcess));
            OnPropertyChanged(nameof(InspectionStateLabel));
            OnPropertyChanged(nameof(InspectionTone));
            OnPropertyChanged(nameof(InspectionMessage));
            OnPropertyChanged(nameof(InspectionChangeText));
            OnPropertyChanged(nameof(InspectionAccessNote));
            OnPropertyChanged(nameof(HasInspectionResult));
            OnPropertyChanged(nameof(RobloxModuleCountText));
            RobloxModulesView?.Refresh();
            InspectRobloxProcessCommand?.RaiseCanExecuteChanged();
            RefreshRobloxProcessesCommand?.RaiseCanExecuteChanged();
            CancelInspectionCommand?.RaiseCanExecuteChanged();
        }
    }

    private void CancelInspection()
    {
        _inspectCts?.Cancel();
    }

    private bool FilterModule(object item)
    {
        if (item is not RobloxModuleInfo module) return false;
        if (string.IsNullOrWhiteSpace(_moduleFilter)) return true;
        return module.Name.Contains(_moduleFilter, StringComparison.OrdinalIgnoreCase)
            || module.Path.Contains(_moduleFilter, StringComparison.OrdinalIgnoreCase);
    }

    private void OpenModuleLocation(RobloxModuleInfo? module)
    {
        if (module is null || string.IsNullOrWhiteSpace(module.Path)) return;
        var confirmed = MessageDialog.Show(Owner, "Open module location",
            "This opens File Explorer with the module selected. WTX PC CHECKER does not load, run, or modify the file.",
            "Open location", "Cancel", warning: true);
        if (!confirmed) return;
        if (!WindowsIntegration.OpenFileLocation(module.Path, out var error))
            MessageDialog.Show(Owner, "Location unavailable", error, "OK", null, warning: true);
    }

    private void SetFindingReview(ScanFinding? finding, FindingReviewState state)
    {
        if (finding is null) return;
        finding.ReviewState = state;
        FindingsView?.Refresh();
        OnPropertyChanged(nameof(FindingsReviewSummary));
    }

    public string FindingsReviewSummary
    {
        get
        {
            var needs = Findings.Count(f => f.ReviewState == FindingReviewState.NeedsReview);
            var expected = Findings.Count(f => f.ReviewState == FindingReviewState.Expected);
            var reviewed = Findings.Count(f => f.ReviewState == FindingReviewState.Reviewed);
            return $"{Findings.Count} finding(s)  |  {needs} need review  |  {expected} expected  |  {reviewed} reviewed";
        }
    }

    private async Task ExportReportAsync()
    {
        if (!HasScanOutcome || IsBusy) return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export local scan report",
            FileName = $"WTX-PC-CHECKER-report-{DateTime.Now:yyyyMMdd-HHmmss}.txt",
            Filter = "Text report (*.txt)|*.txt|All files (*.*)|*.*",
            AddExtension = true,
            DefaultExt = ".txt"
        };
        if (dialog.ShowDialog(Owner) != true) return;

        var builder = new System.Text.StringBuilder();
        builder.AppendLine("WTX PC CHECKER - Local Scan Report");
        builder.AppendLine("Made by WTX DEVELOPMENT");
        builder.AppendLine("=================================================");
        builder.AppendLine($"App version: {AppInfo.Version}");
        builder.AppendLine($"Ruleset: embedded local indicator database (no online reputation lookup)");
        builder.AppendLine($"Generated (local time): {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        builder.AppendLine($"Last scan: {LastScanText}");
        builder.AppendLine($"Coverage status: {ScanStatusLabel} ({(ScanState == ScanUiState.Cancelled || ScanState == ScanUiState.Failed ? "INCOMPLETE - not a clean result" : "completed for readable scope")})");
        builder.AppendLine($"Scan scope: {ScanScopeDisplay}");
        builder.AppendLine($"Categories: {ScanConfigurationSummary}");
        builder.AppendLine($"Files checked: {FilesChecked}; directories checked: {DirectoriesChecked}; inaccessible items: {InaccessibleCount}");
        builder.AppendLine($"Findings: {Findings.Count} total ({Findings.Count(f => f.Risk == RiskLevel.High)} high, {Findings.Count(f => f.Risk == RiskLevel.Medium)} medium, {Findings.Count(f => f.Risk is RiskLevel.Low or RiskLevel.Info)} low/info)");
        builder.AppendLine("This report is a defensive aid. It does not prove the PC is clean or infected.");
        builder.AppendLine();

        builder.AppendLine("FINDINGS");
        builder.AppendLine("--------");
        if (Findings.Count == 0)
        {
            builder.AppendLine("No review indicators were flagged in the readable scope. This does not guarantee the PC is clean.");
        }
        else
        {
            foreach (var f in Findings.OrderByDescending(f => f.Risk).ThenBy(f => f.FileName, StringComparer.OrdinalIgnoreCase))
            {
                builder.AppendLine($"[{f.ReportCategoryLabel} | {f.RiskLabel}] {f.ClassificationLabel} - {f.FileName}");
                builder.AppendLine($"  Path: {f.FullPath}");
                builder.AppendLine($"  Type: {f.FileType}; Size: {f.SizeText}; Modified: {f.ModifiedText}");
                builder.AppendLine($"  Category: {f.ReportCategoryLabel} ({f.CategoryLabel}); Confidence: {f.ConfidenceLabel}; Review: {f.ReviewLabel}");
                builder.AppendLine($"  Reason: {f.Explanation}");
                builder.AppendLine($"  Evidence: {f.Evidence}");
                builder.AppendLine($"  Detection: {f.DetectionMethod}");
                builder.AppendLine($"  Limitations: {f.Limitations}");
                if (!string.IsNullOrWhiteSpace(f.Sha256)) builder.AppendLine($"  SHA-256: {f.Sha256}");
                builder.AppendLine();
            }
        }

        if (InaccessibleAreas.Count > 0)
        {
            builder.AppendLine("SKIPPED / INACCESSIBLE LOCATIONS");
            builder.AppendLine("---------------------------------");
            foreach (var area in InaccessibleAreas)
                builder.AppendLine($"{area.Path} - {area.Reason}");
            builder.AppendLine();
        }

        if (ArchiveIssues.Count > 0)
        {
            builder.AppendLine("ARCHIVES NOT FULLY CHECKED");
            builder.AppendLine("--------------------------");
            foreach (var issue in ArchiveIssues)
                builder.AppendLine($"{issue.Path} - {issue.Reason}");
            builder.AppendLine();
        }

        try
        {
            await File.WriteAllTextAsync(dialog.FileName, builder.ToString());
            MessageDialog.Show(Owner, "Report exported",
                "The local report was written to the location you chose. No scan data was uploaded anywhere.",
                "OK", null);
        }
        catch (Exception ex)
        {
            MessageDialog.Show(Owner, "Report export failed",
                $"The report could not be written. {ex.Message}", "OK", null, warning: true);
        }
    }

    private void OnStaffAuthenticated(StaffAccount account)
    {
        _staffAccount = account;
        IsStaffMode = true;
        _isParticipantMode = false;
        OnPropertyChanged(nameof(IsParticipantMode));
        StaffWorkspace = new StaffWorkspaceViewModel(_staffBackend, account);
        OnPropertyChanged(nameof(StaffWorkspace));
        OnPropertyChanged(nameof(StaffActorLine));
        IsAuthenticated = true;
        CurrentPageKey = "dashboard";
        OnPropertyChanged(nameof(ShowStaffChrome));
    }

    private void OnParticipantConsentGiven(string caseId)
    {
        _participantCaseId = caseId;
        _participantCaseTitle = Auth.ConsentCaseTitle;
        OnPropertyChanged(nameof(ParticipantCaseTitle));

        _staffAccount = null;
        StaffWorkspace = null;
        OnPropertyChanged(nameof(StaffWorkspace));
        OnPropertyChanged(nameof(StaffActorLine));
        IsStaffMode = false;
        _isParticipantMode = true;
        OnPropertyChanged(nameof(IsParticipantMode));

        ScanRobloxExecutables = true;
        ScanLuaScripts = true;
        IncludeWindowsSecurity = false;
        PrepareParticipantScope();
        _activeProfileKind = ScanProfileKind.Roblox;
        _selectedProfileOption = ProfileOptions.FirstOrDefault(p => p.Kind == ScanProfileKind.Roblox);
        OnPropertyChanged(nameof(SelectedProfile));
        OnPropertyChanged(nameof(ActiveProfileTitle));
        OnPropertyChanged(nameof(ActiveProfileDescription));
        OnPropertyChanged(nameof(ActiveProfileShortTitle));
        OnPropertyChanged(nameof(ScanRobloxExecutables));
        OnPropertyChanged(nameof(ScanLuaScripts));
        OnPropertyChanged(nameof(IncludeWindowsSecurity));

        IsAuthenticated = true;
        _suppressProfilePresetOnPageChange = true;
        CurrentPageKey = "roblox";
        _suppressProfilePresetOnPageChange = false;
        OnPropertyChanged(nameof(ShowStaffChrome));
        _ = StartScanAsync();
    }

    private void PrepareParticipantScope()
    {
        foreach (var drive in Drives) drive.IsSelected = false;
        foreach (var location in CommonFolders) location.IsSelected = false;
        foreach (var location in CustomFolders) location.IsSelected = false;
        foreach (var location in GameFolders)
            location.IsSelected = location.Kind == ScanLocationKind.Roblox;

        if (!GameFolders.Any(l => l.IsSelected))
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox");
            var option = new ScanLocationOption
            {
                Label = "Roblox installation and versions",
                Path = path,
                Kind = ScanLocationKind.Roblox,
                IsSelected = true
            };
            option.PropertyChanged += LocationOnPropertyChanged;
            GameFolders.Add(option);
        }

        RaiseScopeProperties();
    }

    private void SignOutStaff()
    {
        _staffAccount = null;
        StaffWorkspace = null;
        OnPropertyChanged(nameof(StaffWorkspace));
        OnPropertyChanged(nameof(StaffActorLine));
        IsAuthenticated = false;
        IsStaffMode = false;
        _isParticipantMode = false;
        OnPropertyChanged(nameof(IsParticipantMode));
        OnPropertyChanged(nameof(ShowStaffChrome));
        Auth.Reactivate();
    }

    private async Task SubmitParticipantReportAsync()
    {
        try
        {
            var cancelled = ScanState == ScanUiState.Cancelled;
            var failed = ScanState == ScanUiState.Failed;
            var incomplete = cancelled || failed || InaccessibleCount > 0 || _findingLimitReached;

            if (cancelled)
                AddIntegrityFinding("Scan cancelled", "The scan was cancelled before the selected scope was completed.",
                    "Coverage is Incomplete. Locations that were not reached were not checked.");
            if (failed)
                AddIntegrityFinding("Scan failed", "The scan stopped because of an unexpected error.",
                    "Coverage is Incomplete. No conclusion can be drawn from this run.");
            if (_findingLimitReached)
                AddIntegrityFinding("Finding limit reached", "The scan stopped collecting findings after the configured limit.",
                    "Additional indicators may exist beyond the reported findings.");
            if (InaccessibleCount > 0)
                AddIntegrityFinding("Inaccessible locations", $"{InaccessibleCount} location(s) could not be read during the scan.",
                    "Those locations were not checked. This is a coverage limitation, not proof of cheating.");

            await TryAddParticipantProcessFindingsAsync();

            var coverage = incomplete ? "Incomplete" : "Completed";
            var report = new ScanReportRecord
            {
                CaseId = _participantCaseId,
                CaseTitle = _participantCaseTitle,
                DeviceAlias = _staffBackend.GetOrCreateInstallationId(),
                AppVersion = AppInfo.Version,
                RulesetVersion = "Embedded local indicator database (no online lookup)",
                CoverageStatus = coverage,
                ScanScope = ScanScopeDisplay,
                Categories = ScanConfigurationSummary,
                FilesChecked = FilesChecked,
                DirectoriesChecked = DirectoriesChecked,
                InaccessibleCount = InaccessibleCount,
                InaccessibleAreas = InaccessibleAreas
                    .Select(a => new ReportInaccessibleArea { Path = a.Path, Reason = a.Reason })
                    .ToList(),
                Findings = Findings.Select(ToReportFinding).ToList()
            };

            var result = await Task.Run(() => _staffBackend.SubmitReport(report));
            if (result.Success)
            {
                ParticipantResultTone = coverage == "Completed" ? "Positive" : "Warning";
                ParticipantResultTitle = coverage == "Completed" ? "Scan report sent" : "Incomplete scan report sent";
                ParticipantResultDetail = coverage == "Completed"
                    ? $"The consented Roblox scan report for case \"{_participantCaseTitle}\" was delivered to staff. Coverage: Completed. Findings: {report.Findings.Count}. A completed scan does not prove the PC is clean."
                    : $"The report for case \"{_participantCaseTitle}\" was delivered and marked Incomplete. Coverage is partial or the scan was interrupted. Findings: {report.Findings.Count}. Staff will review it with that limitation.";
            }
            else
            {
                ParticipantResultTone = "Danger";
                ParticipantResultTitle = "Report could not be sent";
                ParticipantResultDetail = $"{result.Error} The local scan result was not delivered to staff.";
            }
        }
        catch (Exception ex)
        {
            ParticipantResultTone = "Danger";
            ParticipantResultTitle = "Report could not be sent";
            ParticipantResultDetail = $"An unexpected error occurred while preparing the report: {ex.Message}";
        }

        CurrentPageKey = "report-sent";
    }

    private void AppendRobloxReferenceLimitation()
    {
        if (_referenceLimitationAdded) return;
        _referenceLimitationAdded = true;
        AddIntegrityFinding("Version-aware Roblox reference not configured",
            "No signed, version-aware reference hash list is configured in this build. Roblox client checks used local file signatures and publisher metadata only.",
            "Without a trusted version-aware reference, official file contents cannot be hash-compared. Files were not executed or modified.");
    }

    private void AppendRobloxActivityFindings()
    {
        if (_activityFindingsAdded) return;
        _activityFindingsAdded = true;
        var tokens = _indicators.ExecutorNameTokens.Select(t => t.Token);
        var result = RobloxActivityService.Query(tokens);
        if (!result.Accessible)
        {
            AddIntegrityFinding("Roblox execution records unavailable", result.Limitation,
                "Windows Prefetch is a partial execution record. Missing or unreadable Prefetch data is a coverage limitation, not proof of anything.");
            return;
        }

        foreach (var record in result.Records)
        {
            Findings.Add(new ScanFinding
            {
                FileName = record.Name,
                FullPath = record.Path,
                FileType = "Prefetch execution record",
                Explanation = "Windows Prefetch contains a record whose name matches Roblox or a configured related tool. This is a historical activity indicator, not proof that the tool was used to cheat.",
                DetectionMethod = "Read-only Windows Prefetch file metadata (no prefetch parsing)",
                Limitations = "Prefetch usually stores only a recent execution time and can be disabled. It cannot recover deleted files or provide a complete process history. Missing entries are not proof of removal.",
                Category = FindingCategory.RobloxActivity,
                Classification = FindingClassification.UnknownFile,
                Confidence = ConfidenceLevel.Low,
                Risk = RiskLevel.Low,
                Evidence = $"Source: {record.Path}; Last Prefetch record update (UTC): {record.LastWriteUtc:yyyy-MM-dd HH:mm:ss}.",
                ModifiedUtc = record.LastWriteUtc
            });
        }
    }

    private void AddIntegrityFinding(string name, string explanation, string limitations)
    {
        Findings.Add(new ScanFinding
        {
            FileName = name,
            FullPath = "(scan coverage)",
            FileType = "Scan integrity",
            Explanation = explanation,
            DetectionMethod = "Scan coverage accounting",
            Limitations = limitations,
            Category = FindingCategory.ScanIntegrity,
            Classification = FindingClassification.PotentiallySuspicious,
            Confidence = ConfidenceLevel.High,
            Risk = RiskLevel.Low,
            Evidence = explanation,
            ModifiedUtc = DateTime.UtcNow
        });
    }

    private async Task TryAddParticipantProcessFindingsAsync()
    {
        try
        {
            var candidates = RobloxProcessInspector.FindCandidates();
            var official = candidates.FirstOrDefault(c => c.LooksOfficial);
            if (official is null)
            {
                AddUnableToCheckFinding("Roblox process inspection", "No official Roblox client process was running or accessible during this scan.",
                    "Process and module inspection was not performed. Only file checks ran.");
                return;
            }

            var result = await Task.Run(() => RobloxProcessInspector.Inspect(official, CancellationToken.None))
                .WaitAsync(TimeSpan.FromSeconds(45));

            if (result.State != InspectorState.Completed)
            {
                var reason = result.AccessDenied
                    ? "Windows denied access to part of the process module list."
                    : result.ProcessEnded
                        ? "The Roblox process ended during inspection."
                        : result.Message;
                AddUnableToCheckFinding("Roblox process inspection", string.IsNullOrWhiteSpace(reason)
                    ? "The Roblox process could not be fully inspected."
                    : reason, "Module inspection is read-only and may miss manually mapped code or scripts.");
            }

            var reviewModules = result.Modules.Where(m => m.IsReviewLocation).Take(60).ToList();
            foreach (var module in reviewModules)
            {
                Findings.Add(new ScanFinding
                {
                    FileName = module.Name,
                    FullPath = string.IsNullOrWhiteSpace(module.Path) ? "(module path unavailable)" : module.Path,
                    FileType = "Loaded module",
                    Explanation = "This module loaded by the official Roblox client is in a writable or temporary location. That can be legitimate, but deserves human review.",
                    DetectionMethod = "Read-only process module enumeration and signature check",
                    Limitations = "Ordinary module enumeration may not show every form of injected or manually mapped code. This is not proof of cheating.",
                    Category = FindingCategory.ProcessModule,
                    Classification = FindingClassification.PotentiallySuspicious,
                    Confidence = ConfidenceLevel.Medium,
                    Risk = RiskLevel.Medium,
                    Evidence = $"Location reason: {module.LocationReason}. Signature: {module.Signature.StatusText}; publisher: {module.Signature.Subject ?? "none"}.",
                    SizeBytes = module.SizeBytes,
                    ModifiedUtc = DateTime.UtcNow,
                    Signature = module.Signature,
                    Sha256 = module.Sha256,
                    HashNote = module.HashNote
                });
            }

            if (result.ModulesAddedDuringInspection.Count > 0 || result.ModulesRemovedDuringInspection.Count > 0)
            {
                Findings.Add(new ScanFinding
                {
                    FileName = "Module list changed during inspection",
                    FullPath = "(Roblox process)",
                    FileType = "Scan integrity",
                    Explanation = "Modules were added or removed while the module list was being inspected. This is a review item, not proof of injection.",
                    DetectionMethod = "Before/after read-only module inventory comparison",
                    Limitations = "Module load order changes naturally; compare the names and paths before drawing conclusions.",
                    Category = FindingCategory.ScanIntegrity,
                    Classification = FindingClassification.PotentiallySuspicious,
                    Confidence = ConfidenceLevel.Low,
                    Risk = RiskLevel.Low,
                    Evidence = $"Added: {string.Join(", ", result.ModulesAddedDuringInspection.Take(20))}; removed: {string.Join(", ", result.ModulesRemovedDuringInspection.Take(20))}.",
                    ModifiedUtc = DateTime.UtcNow
                });
            }
        }
        catch (TimeoutException)
        {
            AddUnableToCheckFinding("Roblox process inspection", "Process inspection did not finish within 45 seconds.",
                "The module list may be incomplete; no conclusion about the running Roblox process can be drawn.");
        }
        catch (Exception ex)
        {
            AddUnableToCheckFinding("Roblox process inspection", $"Process inspection failed: {ex.Message}",
                "The module list was not read. File checks are unaffected.");
        }
    }

    private void AddUnableToCheckFinding(string name, string explanation, string limitations)
    {
        Findings.Add(new ScanFinding
        {
            FileName = name,
            FullPath = "(not inspected)",
            FileType = "Unable to check",
            Explanation = explanation,
            DetectionMethod = "Coverage reporting",
            Limitations = limitations,
            Category = FindingCategory.UnableToCheck,
            Classification = FindingClassification.PotentiallySuspicious,
            Confidence = ConfidenceLevel.Low,
            Risk = RiskLevel.Info,
            Evidence = explanation,
            ModifiedUtc = DateTime.UtcNow
        });
    }

    private static ReportFinding ToReportFinding(ScanFinding f, int index) => new()
    {
        Index = index,
        FileName = f.FileName,
        FullPath = f.FullPath,
        FileType = f.FileType,
        Explanation = f.Explanation,
        Evidence = f.Evidence,
        DetectionMethod = f.DetectionMethod,
        Limitations = f.Limitations,
        ReportCategory = f.ReportCategoryLabel,
        ClassificationLabel = f.ClassificationLabel,
        RiskLabel = f.RiskLabel,
        ConfidenceLabel = f.ConfidenceLabel,
        Sha256 = f.Sha256,
        SignatureSummary = f.Signature.Subject is not null
            ? $"{f.Signature.StatusText} - {f.Signature.Subject}"
            : f.Signature.StatusText,
        SizeBytes = f.SizeBytes,
        ModifiedUtc = f.ModifiedUtc,
        ReviewState = f.ReviewState,
        ReviewNote = f.ReviewNote
    };

    private bool _isCleanerScanning;
    private string _cleanerNote = "Run the preview to list candidate temporary files. Nothing is removed without your confirmation.";
    private int _cleanerInaccessible;

    public bool IsCleanerScanning => _isCleanerScanning;
    public bool HasCleanerCandidates => CleanerCandidates.Count > 0;
    public string CleanerNote
    {
        get => _cleanerNote;
        private set => SetProperty(ref _cleanerNote, value);
    }
    public string CleanerTotalText => AppFormat.Bytes(CleanerCandidates.Sum(c => c.SizeBytes));
    public string CleanerSelectedText
    {
        get
        {
            var selected = CleanerCandidates.Where(c => c.IsSelected).ToList();
            return selected.Count == 0
                ? "No files selected"
                : $"{selected.Count} file(s) selected  |  {AppFormat.Bytes(selected.Sum(c => c.SizeBytes))}";
        }
    }
    public string CleanerCandidatesText => CleanerCandidates.Count == 0
        ? "No candidate temporary files are listed yet."
        : $"{CleanerCandidates.Count} candidate file(s)  |  {CleanerTotalText}" + (_cleanerInaccessible > 0 ? $"  |  {AppFormat.Count(_cleanerInaccessible)} could not be read" : string.Empty);

    private async Task ScanCleanerAsync()
    {
        if (IsCleanerScanning || IsBusy) return;
        _isCleanerScanning = true;
        OnPropertyChanged(nameof(IsCleanerScanning));
        ScanCleanerCommand?.RaiseCanExecuteChanged();
        CleanerCandidates.Clear();
        CleanerNote = "Scanning temporary folders read-only...";
        try
        {
            var result = await Task.Run(() => PcCleanerService.Scan(CancellationToken.None));
            foreach (var candidate in result.Candidates)
            {
                candidate.PropertyChanged += CleanerCandidate_PropertyChanged;
                CleanerCandidates.Add(candidate);
            }
            _cleanerInaccessible = result.InaccessibleCount;
            CleanerNote = result.Note;
        }
        catch
        {
            CleanerNote = "The temporary-folder preview failed. Nothing was changed.";
        }
        finally
        {
            _isCleanerScanning = false;
            OnPropertyChanged(nameof(IsCleanerScanning));
            OnPropertyChanged(nameof(HasCleanerCandidates));
            OnPropertyChanged(nameof(CleanerTotalText));
            OnPropertyChanged(nameof(CleanerCandidatesText));
            OnPropertyChanged(nameof(CleanerSelectedText));
            ScanCleanerCommand?.RaiseCanExecuteChanged();
            RecycleCleanerSelectionCommand?.RaiseCanExecuteChanged();
        }
    }

    private void CleanerCandidate_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(CleanerCandidate.IsSelected)) return;
        OnPropertyChanged(nameof(CleanerSelectedText));
        RecycleCleanerSelectionCommand?.RaiseCanExecuteChanged();
    }

    private async Task RecycleCleanerSelectionAsync()
    {
        var selected = CleanerCandidates.Where(c => c.IsSelected).Select(c => c.Path).ToList();
        if (selected.Count == 0) return;
        var confirmed = MessageDialog.Show(Owner, "Move selected files to the Recycle Bin",
            $"This will move {selected.Count} file(s) ({CleanerSelectedText}) from the Windows temporary folder to the Recycle Bin.\n\n" +
            "Files currently in use by a program may fail to move. Nothing outside the temporary folder is ever touched. " +
            "You can restore files from the Recycle Bin. Continue?",
            "Move to Recycle Bin", "Cancel", warning: true);
        if (!confirmed) return;

        var result = await Task.Run(() => PcCleanerService.Recycle(selected));
        CleanerNote = result.note;
        foreach (var path in selected)
        {
            var candidate = CleanerCandidates.FirstOrDefault(c => c.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
            if (candidate is not null && !File.Exists(path))
            {
                candidate.PropertyChanged -= CleanerCandidate_PropertyChanged;
                CleanerCandidates.Remove(candidate);
            }
        }
        OnPropertyChanged(nameof(HasCleanerCandidates));
        OnPropertyChanged(nameof(CleanerTotalText));
        OnPropertyChanged(nameof(CleanerCandidatesText));
        OnPropertyChanged(nameof(CleanerSelectedText));
        RecycleCleanerSelectionCommand?.RaiseCanExecuteChanged();
    }

    private void OpenCleanerItem(CleanerCandidate? candidate)
    {
        if (candidate is null) return;
        var confirmed = MessageDialog.Show(Owner, "Open file location",
            "This opens File Explorer with the file selected. WTX PC CHECKER does not run or modify it.",
            "Open location", "Cancel", warning: true);
        if (!confirmed) return;
        if (!WindowsIntegration.OpenFileLocation(candidate.Path, out var error))
            MessageDialog.Show(Owner, "Location unavailable", error, "OK", null, warning: true);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _updateTimer.Stop();
        _scanTimer.Stop();
        _defenderTimer.Stop();
        _scanCts?.Cancel();
        _defenderCts?.Cancel();
        _securityCts?.Cancel();
        _updateCts?.Cancel();
        _scanCts?.Dispose();
        _defenderCts?.Dispose();
        _securityCts?.Dispose();
        _updateCts?.Dispose();
        _inspectCts?.Cancel();
        _inspectCts?.Dispose();
        _updateService.Dispose();
        SystemParameters.StaticPropertyChanged -= SystemParameters_StaticPropertyChanged;
        foreach (var drive in Drives) drive.PropertyChanged -= DriveOnPropertyChanged;
    }
}















































