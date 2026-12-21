using WtxPcCheck.Models;
using WtxPcCheck.Services;

namespace WtxPcCheck.ViewModels;

public enum AuthScreen
{
    StaffLogin,
    OwnerSetup,
    ScanCode,
    Consent
}

public sealed class AuthViewModel : ObservableObject
{
    private readonly LocalStaffBackend _backend;
    private readonly Action<StaffAccount> _onStaffAuthenticated;
    private readonly Action<string> _onParticipantConsentGiven;

    private AuthScreen _screen;
    private bool _isFlowActive = true;
    private string _username = string.Empty;
    private string _password = string.Empty;
    private string _confirmPassword = string.Empty;
    private string _code = string.Empty;
    private string _errorText = string.Empty;
    private bool _consentChecked;
    private string _consentCaseId = string.Empty;
    private string _consentCaseTitle = string.Empty;
    private string _validatedCode = string.Empty;

    public AuthViewModel(
        LocalStaffBackend backend,
        Action<StaffAccount> onStaffAuthenticated,
        Action<string> onParticipantConsentGiven)
    {
        _backend = backend;
        _onStaffAuthenticated = onStaffAuthenticated;
        _onParticipantConsentGiven = onParticipantConsentGiven;

        ShowScanCodeCommand = new RelayCommand(ShowScanCode);
        ShowStaffLoginCommand = new RelayCommand(ShowStaffLogin);
        SignInCommand = new AsyncRelayCommand(SignInAsync, () => !IsBusy);
        SetupOwnerCommand = new AsyncRelayCommand(SetupOwnerAsync, () => !IsBusy);
        VerifyCodeCommand = new AsyncRelayCommand(VerifyCodeAsync, () => !IsBusy);
        StartConsentCommand = new AsyncRelayCommand(StartConsentAsync, () => !IsBusy);
        CancelConsentCommand = new RelayCommand(CancelConsent);

        _screen = _backend.HasOwner() ? AuthScreen.StaffLogin : AuthScreen.OwnerSetup;
    }

    public RelayCommand ShowScanCodeCommand { get; }
    public RelayCommand ShowStaffLoginCommand { get; }
    public AsyncRelayCommand SignInCommand { get; }
    public AsyncRelayCommand SetupOwnerCommand { get; }
    public AsyncRelayCommand VerifyCodeCommand { get; }
    public AsyncRelayCommand StartConsentCommand { get; }
    public RelayCommand CancelConsentCommand { get; }

    public string BackendModeLabel => BackendMode.ModeLabel;
    public string BackendModeDescription => BackendMode.Description;
    public string BackendEndpointNote => BackendMode.EndpointNote;

    public bool IsFlowActive
    {
        get => _isFlowActive;
        private set => SetProperty(ref _isFlowActive, value);
    }

    public AuthScreen Screen
    {
        get => _screen;
        private set
        {
            if (!SetProperty(ref _screen, value)) return;
            OnPropertyChanged(nameof(IsStaffLogin));
            OnPropertyChanged(nameof(IsOwnerSetup));
            OnPropertyChanged(nameof(IsScanCode));
            OnPropertyChanged(nameof(IsConsent));
            ErrorText = string.Empty;
        }
    }

    public bool IsStaffLogin => Screen == AuthScreen.StaffLogin;
    public bool IsOwnerSetup => Screen == AuthScreen.OwnerSetup;
    public bool IsScanCode => Screen == AuthScreen.ScanCode;
    public bool IsConsent => Screen == AuthScreen.Consent;

    public string Username
    {
        get => _username;
        set { if (SetProperty(ref _username, value)) ErrorText = string.Empty; }
    }

    public string Password
    {
        get => _password;
        private set => SetProperty(ref _password, value);
    }

    public string ConfirmPassword
    {
        get => _confirmPassword;
        private set => SetProperty(ref _confirmPassword, value);
    }

    public string Code
    {
        get => _code;
        set { if (SetProperty(ref _code, value)) ErrorText = string.Empty; }
    }

    public string ErrorText
    {
        get => _errorText;
        private set
        {
            if (SetProperty(ref _errorText, value)) OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorText);

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetProperty(ref _isBusy, value)) return;
            SignInCommand.RaiseCanExecuteChanged();
            SetupOwnerCommand.RaiseCanExecuteChanged();
            VerifyCodeCommand.RaiseCanExecuteChanged();
            StartConsentCommand.RaiseCanExecuteChanged();
        }
    }
    private bool _isBusy;

    public bool ConsentChecked
    {
        get => _consentChecked;
        set => SetProperty(ref _consentChecked, value);
    }

    public string ConsentCaseId => _consentCaseId;
    public string ConsentCaseTitle => _consentCaseTitle;
    public string ConsentScopeText =>
        "Checks that will run: Roblox installation and user-data locations, Roblox-related file metadata and digital signatures, " +
        "local indicator rules for known executor/loader artifacts, Lua script context (never executed), official Roblox client file " +
        "signature checks, and read-only module inspection when an official Roblox process is available. Windows Security/Defender " +
        "status is read when available. WTX PC CHECKER does not inspect process memory, dump the Roblox client, recover deleted " +
        "files, inject code, or scan unrelated personal documents.";
    public string ConsentPrivacyText =>
        "Report fields sent to staff: the linked case, app and ruleset versions, a random local installation alias, coverage status, " +
        "scan scope and categories, file counts, finding details (name, path, type, size, modified time, SHA-256 when calculated, " +
        "signature/publisher summary, evidence, explanation, limitations), inaccessible locations, and timestamps. File contents are " +
        "never uploaded. In local development mode the report is stored on this PC and visible to staff accounts on this PC until " +
        "staff delete it or the local development store is removed. You can ask staff to delete the report. No data is collected " +
        "or transmitted before you consent and start the scan.";
    public string ConsentLimitsText =>
        "A scan cannot detect every executor, script, injection method, or malware sample. Unsigned or unfamiliar files are review " +
        "indicators, not proof. A cancelled, interrupted, or partially unreadable scan is reported as Incomplete and is not a clean result.";

    public void SetPassword(string value)
    {
        Password = value;
        ErrorText = string.Empty;
    }

    public void SetConfirmPassword(string value)
    {
        ConfirmPassword = value;
        ErrorText = string.Empty;
    }

    public void SetCode(string value)
    {
        Code = value;
    }

    public void Reactivate()
    {
        Username = string.Empty;
        Password = string.Empty;
        ConfirmPassword = string.Empty;
        Code = string.Empty;
        ConsentChecked = false;
        _consentCaseId = string.Empty;
        _consentCaseTitle = string.Empty;
        _validatedCode = string.Empty;
        ErrorText = string.Empty;
        Screen = _backend.HasOwner() ? AuthScreen.StaffLogin : AuthScreen.OwnerSetup;
        IsFlowActive = true;
    }

    public void ShowStaffLogin()
    {
        if (!_backend.HasOwner())
        {
            Screen = AuthScreen.OwnerSetup;
            return;
        }
        Code = string.Empty;
        ConsentChecked = false;
        Screen = AuthScreen.StaffLogin;
    }

    public void ShowScanCode()
    {
        Username = string.Empty;
        Password = string.Empty;
        ConfirmPassword = string.Empty;
        ConsentChecked = false;
        _consentCaseId = string.Empty;
        _consentCaseTitle = string.Empty;
        _validatedCode = string.Empty;
        Screen = AuthScreen.ScanCode;
    }

    private async Task SignInAsync()
    {
        if (IsBusy) return;
        ErrorText = string.Empty;
        if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrEmpty(Password))
        {
            ErrorText = "Enter your staff username and password.";
            return;
        }

        IsBusy = true;
        try
        {
            var result = await Task.Run(() => _backend.Login(Username, Password));
            if (!result.Success || result.Account is null)
            {
                ErrorText = result.Error;
                return;
            }

            Password = string.Empty;
            IsFlowActive = false;
            _onStaffAuthenticated(result.Account);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task SetupOwnerAsync()
    {
        if (IsBusy) return;
        ErrorText = string.Empty;
        if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrEmpty(Password))
        {
            ErrorText = "Choose an owner username and password.";
            return;
        }
        if (!string.Equals(Password, ConfirmPassword, StringComparison.Ordinal))
        {
            ErrorText = "The passwords do not match.";
            return;
        }

        IsBusy = true;
        try
        {
            var username = Username;
            var password = Password;
            var setup = await Task.Run(() => _backend.SetupOwner(username, password));
            if (!setup.Success)
            {
                ErrorText = setup.Error;
                return;
            }

            var login = await Task.Run(() => _backend.Login(username, password));
            if (!login.Success || login.Account is null)
            {
                ErrorText = "The owner account was created, but sign-in failed. Try signing in again.";
                Screen = AuthScreen.StaffLogin;
                return;
            }

            Password = string.Empty;
            ConfirmPassword = string.Empty;
            IsFlowActive = false;
            _onStaffAuthenticated(login.Account);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task VerifyCodeAsync()
    {
        if (IsBusy) return;
        ErrorText = string.Empty;
        if (string.IsNullOrWhiteSpace(Code))
        {
            ErrorText = "Enter the scan code given to you by staff.";
            return;
        }

        IsBusy = true;
        try
        {
            var entered = Code;
            var result = await Task.Run(() => _backend.ValidateCode(entered));
            if (!result.Success)
            {
                ErrorText = result.Error;
                return;
            }

            _consentCaseId = result.CaseId;
            _consentCaseTitle = result.CaseTitle;
            _validatedCode = entered;
            ConsentChecked = false;
            OnPropertyChanged(nameof(ConsentCaseTitle));
            Screen = AuthScreen.Consent;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task StartConsentAsync()
    {
        if (IsBusy) return;
        ErrorText = string.Empty;
        if (!ConsentChecked)
        {
            ErrorText = "Confirm that you have read the scan scope and privacy notice before starting.";
            return;
        }

        IsBusy = true;
        try
        {
            var caseId = _consentCaseId;
            var code = _validatedCode;
            string title = string.Empty;
            var consume = await Task.Run(() =>
            {
                var result = _backend.ConsumeCode(caseId, code, out var consumedTitle);
                return (result, consumedTitle);
            });
            if (!consume.result.Success)
            {
                ErrorText = consume.result.Error;
                Screen = AuthScreen.ScanCode;
                return;
            }

            _consentCaseTitle = consume.consumedTitle;
            IsFlowActive = false;
            _onParticipantConsentGiven(caseId);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void CancelConsent()
    {
        ConsentChecked = false;
        _consentCaseId = string.Empty;
        _consentCaseTitle = string.Empty;
        _validatedCode = string.Empty;
        Screen = AuthScreen.ScanCode;
    }
}
