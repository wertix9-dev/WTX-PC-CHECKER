using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WtxPcCheck.Models;

namespace WtxPcCheck.Services;

public static class BackendMode
{
    public static bool HasProductionEndpoint =>
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WTX_BACKEND_URL"));

    public static bool IsLocalDevelopment => true;

    public const string ModeLabel = "Local development mode";

    public const string Description =
        "No production backend is configured. Staff accounts, scan codes, license keys, and reports are stored only on this PC " +
        "in %LOCALAPPDATA%\\WTX PC CHECKER\\dev-backend. Cross-device staff login and report sync are not available until a real backend is deployed.";

    public static string EndpointNote => HasProductionEndpoint
        ? "WTX_BACKEND_URL is set, but this build has no production backend client. The app stays in local development mode."
        : "Set WTX_BACKEND_URL only when a production backend client is implemented and deployed.";
}

public sealed class BackendResult
{
    public bool Success { get; init; }
    public string Error { get; init; } = string.Empty;
    public static BackendResult Ok() => new() { Success = true };
    public static BackendResult Fail(string error) => new() { Success = false, Error = error };
}

public sealed class LoginResult
{
    public bool Success { get; init; }
    public string Error { get; init; } = string.Empty;
    public StaffAccount? Account { get; init; }
}

public sealed class CaseCreationResult
{
    public bool Success { get; init; }
    public string Error { get; init; } = string.Empty;
    public ScanCaseRecord? Case { get; init; }
    public string? PlaintextCode { get; init; }
}

public sealed class CodeValidationResult
{
    public bool Success { get; init; }
    public string Error { get; init; } = string.Empty;
    public string CaseId { get; init; } = string.Empty;
    public string CaseTitle { get; init; } = string.Empty;
}

public sealed class LicenseCreationResult
{
    public bool Success { get; init; }
    public string Error { get; init; } = string.Empty;
    public LicenseKeyRecord? Key { get; init; }
    public string? PlaintextKey { get; init; }
}

/// <summary>
/// File-backed local development implementation of the staff/licensing/report backend.
/// It is intentionally labeled as local development mode. Production deployments must replace it
/// with an authenticated server-side implementation using the same operations.
/// </summary>
public sealed class LocalStaffBackend
{
    private const int Pbkdf2Iterations = 100_000;
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private readonly object _sync = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public bool HasOwner()
    {
        lock (_sync)
        {
            var data = Load();
            return data.Staff.Any(s => s.Role == StaffRole.Owner && s.RevokedUtc is null);
        }
    }

    public IReadOnlyList<StaffAccount> GetStaff()
    {
        lock (_sync)
        {
            var data = Load();
            return data.Staff
                .OrderBy(s => s.RevokedUtc is not null)
                .ThenBy(s => s.Role)
                .ThenBy(s => s.Username, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    public BackendResult SetupOwner(string username, string password)
    {
        var name = (username ?? string.Empty).Trim();
        var validation = ValidateUsername(name) ?? ValidatePassword(password);
        if (validation is not null) return BackendResult.Fail(validation);

        lock (_sync)
        {
            var data = Load();
            if (data.Staff.Any(s => s.Role == StaffRole.Owner && s.RevokedUtc is null))
                return BackendResult.Fail("An owner account already exists. Sign in with the owner account instead.");

            var (hash, salt) = HashPassword(password);
            var owner = new StaffAccount
            {
                Username = name,
                Role = StaffRole.Owner,
                PasswordHash = hash,
                Salt = salt,
                CreatedUtc = DateTimeOffset.UtcNow
            };
            data.Staff.Add(owner);
            AddAudit(data, name, "Owner account created", "Local development mode bootstrap.");
            Save(data);
            return BackendResult.Ok();
        }
    }

    public LoginResult Login(string username, string password)
    {
        var name = (username ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(password))
            return new LoginResult { Error = "Enter your username and password." };

        lock (_sync)
        {
            var data = Load();
            var account = data.Staff.FirstOrDefault(s =>
                string.Equals(s.Username, name, StringComparison.OrdinalIgnoreCase));
            if (account is null || !VerifyPassword(password, account.PasswordHash, account.Salt))
                return new LoginResult { Error = "The username or password is not correct." };
            if (account.RevokedUtc is not null)
                return new LoginResult { Error = "This staff account has been revoked. Ask the owner to restore access." };

            account.LastLoginUtc = DateTimeOffset.UtcNow;
            AddAudit(data, account.Username, "Staff signed in", $"{account.RoleLabel} account.");
            Save(data);
            return new LoginResult { Success = true, Account = account };
        }
    }

    public BackendResult AddStaff(StaffAccount actor, string username, string password, StaffRole role)
    {
        if (actor.Role != StaffRole.Owner)
            return BackendResult.Fail("Only the owner can add staff accounts.");
        if (role == StaffRole.Owner)
            return BackendResult.Fail("Additional owner accounts are not supported in local development mode.");

        var name = (username ?? string.Empty).Trim();
        var validation = ValidateUsername(name) ?? ValidatePassword(password);
        if (validation is not null) return BackendResult.Fail(validation);

        lock (_sync)
        {
            var data = Load();
            if (data.Staff.Any(s => string.Equals(s.Username, name, StringComparison.OrdinalIgnoreCase)))
                return BackendResult.Fail("A staff account with that username already exists.");

            var (hash, salt) = HashPassword(password);
            data.Staff.Add(new StaffAccount
            {
                Username = name,
                Role = role,
                PasswordHash = hash,
                Salt = salt,
                CreatedUtc = DateTimeOffset.UtcNow
            });
            AddAudit(data, actor.Username, "Staff account created", $"{name} ({RoleLabel(role)}).");
            Save(data);
            return BackendResult.Ok();
        }
    }

    public BackendResult RevokeStaff(StaffAccount actor, StaffAccount target)
    {
        if (actor.Role != StaffRole.Owner)
            return BackendResult.Fail("Only the owner can revoke staff accounts.");
        if (string.Equals(actor.Username, target.Username, StringComparison.OrdinalIgnoreCase))
            return BackendResult.Fail("You cannot revoke your own active owner account.");
        if (target.RevokedUtc is not null)
            return BackendResult.Fail("That staff account is already revoked.");

        lock (_sync)
        {
            var data = Load();
            var account = data.Staff.FirstOrDefault(s => s.Id == target.Id);
            if (account is null) return BackendResult.Fail("The staff account no longer exists.");
            if (account.Role == StaffRole.Owner &&
                data.Staff.Count(s => s.Role == StaffRole.Owner && s.RevokedUtc is null) <= 1)
                return BackendResult.Fail("The last active owner account cannot be revoked.");

            account.RevokedUtc = DateTimeOffset.UtcNow;
            AddAudit(data, actor.Username, "Staff account revoked", account.Username);
            Save(data);
            return BackendResult.Ok();
        }
    }

    public CaseCreationResult CreateCase(StaffAccount actor, string title, string subjectLabel, int expiryMinutes)
    {
        if (actor.Role is not (StaffRole.Owner or StaffRole.Admin))
            return new CaseCreationResult { Error = "Reviewer accounts cannot create scan cases. Ask an owner or admin." };
        var cleanTitle = (title ?? string.Empty).Trim();
        if (cleanTitle.Length is < 1 or > 120)
            return new CaseCreationResult { Error = "Enter a case title between 1 and 120 characters." };
        var minutes = Math.Clamp(expiryMinutes, 5, 240);

        lock (_sync)
        {
            var data = Load();
            var code = GenerateCode(8);
            var record = new ScanCaseRecord
            {
                Title = cleanTitle,
                SubjectLabel = (subjectLabel ?? string.Empty).Trim(),
                CreatedBy = actor.Username,
                CreatedUtc = DateTimeOffset.UtcNow,
                ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(minutes),
                CodeHash = HashText(NormalizeCode(code))
            };
            data.Cases.Add(record);
            AddAudit(data, actor.Username, "Scan case and code created", $"Case: {cleanTitle}; valid for {minutes} minutes; single use.");
            Save(data);
            return new CaseCreationResult { Success = true, Case = record, PlaintextCode = code };
        }
    }

    public CodeValidationResult ValidateCode(string? code)
    {
        var normalized = NormalizeCode(code);
        if (normalized.Length != 8)
            return new CodeValidationResult { Error = "Enter the 8-character scan code, for example ABCD-EFGH." };

        lock (_sync)
        {
            var data = Load();
            var hash = HashText(normalized);
            var record = data.Cases.FirstOrDefault(c => string.Equals(c.CodeHash, hash, StringComparison.OrdinalIgnoreCase));
            if (record is null)
                return new CodeValidationResult { Error = "That scan code is not valid. Check the code and try again." };
            if (record.CodeRevokedUtc is not null)
                return new CodeValidationResult { Error = "That scan code was revoked by staff. Ask for a new code." };
            if (record.CodeUsedUtc is not null)
                return new CodeValidationResult { Error = "That scan code has already been used. Each code works once." };
            if (DateTimeOffset.UtcNow > record.ExpiresUtc)
                return new CodeValidationResult { Error = "That scan code has expired. Ask staff to create a new code." };

            return new CodeValidationResult { Success = true, CaseId = record.Id, CaseTitle = record.Title };
        }
    }

    public BackendResult ConsumeCode(string caseId, string? code, out string caseTitle)
    {
        caseTitle = string.Empty;
        var normalized = NormalizeCode(code);
        if (normalized.Length != 8) return BackendResult.Fail("Enter the scan code again.");

        lock (_sync)
        {
            var data = Load();
            var hash = HashText(normalized);
            var record = data.Cases.FirstOrDefault(c => c.Id == caseId &&
                                                       string.Equals(c.CodeHash, hash, StringComparison.OrdinalIgnoreCase));
            if (record is null) return BackendResult.Fail("The scan code is no longer valid.");
            if (record.CodeRevokedUtc is not null) return BackendResult.Fail("The scan code was revoked.");
            if (record.CodeUsedUtc is not null) return BackendResult.Fail("The scan code was already used.");
            if (DateTimeOffset.UtcNow > record.ExpiresUtc) return BackendResult.Fail("The scan code has expired.");

            record.CodeUsedUtc = DateTimeOffset.UtcNow;
            caseTitle = record.Title;
            AddAudit(data, "participant", "Scan code used", $"Case: {record.Title} (consent accepted).");
            Save(data);
            return BackendResult.Ok();
        }
    }

    public IReadOnlyList<ScanCaseRecord> GetCases()
    {
        lock (_sync)
        {
            return Load().Cases.OrderByDescending(c => c.CreatedUtc).ToList();
        }
    }

    public BackendResult SubmitReport(ScanReportRecord report)
    {
        if (string.IsNullOrWhiteSpace(report.CaseId))
            return BackendResult.Fail("The report is not linked to a scan case.");

        lock (_sync)
        {
            var data = Load();
            var record = data.Cases.FirstOrDefault(c => c.Id == report.CaseId);
            if (record is null) return BackendResult.Fail("The linked scan case no longer exists.");
            if (record.CodeUsedUtc is null) return BackendResult.Fail("The scan code was not consumed, so the report was not accepted.");

            report.Id = string.IsNullOrWhiteSpace(report.Id) ? Guid.NewGuid().ToString("N") : report.Id;
            report.CaseTitle = record.Title;
            for (var i = 0; i < report.Findings.Count; i++) report.Findings[i].Index = i;

            var existingIndex = data.Reports.FindIndex(r => r.Id == report.Id);
            if (existingIndex >= 0) data.Reports[existingIndex] = report;
            else data.Reports.Add(report);
            record.ReportId = report.Id;

            AddAudit(data, "participant", "Scan report submitted",
                $"Case: {record.Title}; coverage: {report.CoverageStatus}; findings: {report.Findings.Count}.");
            Save(data);
            return BackendResult.Ok();
        }
    }

    public IReadOnlyList<ScanReportRecord> GetReports()
    {
        lock (_sync)
        {
            return Load().Reports.OrderByDescending(r => r.CreatedUtc).ToList();
        }
    }

    public ScanReportRecord? GetReport(string? reportId)
    {
        if (string.IsNullOrWhiteSpace(reportId)) return null;
        lock (_sync)
        {
            return Load().Reports.FirstOrDefault(r => r.Id == reportId);
        }
    }

    public BackendResult UpdateFindingReview(StaffAccount actor, string reportId, int index, FindingReviewState state, string note)
    {
        lock (_sync)
        {
            var data = Load();
            var report = data.Reports.FirstOrDefault(r => r.Id == reportId);
            if (report is null) return BackendResult.Fail("The report no longer exists.");
            if (index < 0 || index >= report.Findings.Count) return BackendResult.Fail("The finding no longer exists.");

            var finding = report.Findings[index];
            finding.ReviewState = state;
            finding.ReviewNote = (note ?? string.Empty).Trim() is { Length: > 500 } trimmed
                ? trimmed[..500]
                : (note ?? string.Empty).Trim();
            AddAudit(data, actor.Username, "Finding review updated",
                $"Case: {report.CaseTitle}; finding: {finding.FileName}; state: {state}.");
            Save(data);
            return BackendResult.Ok();
        }
    }

    public BackendResult DeleteReport(StaffAccount actor, string reportId)
    {
        if (actor.Role is not (StaffRole.Owner or StaffRole.Admin))
            return BackendResult.Fail("Only an owner or admin can delete a report.");
        lock (_sync)
        {
            var data = Load();
            var report = data.Reports.FirstOrDefault(r => r.Id == reportId);
            if (report is null) return BackendResult.Fail("The report no longer exists.");
            data.Reports.Remove(report);
            foreach (var c in data.Cases.Where(c => c.ReportId == reportId)) c.ReportId = null;
            AddAudit(data, actor.Username, "Report deleted", $"Case: {report.CaseTitle}.");
            Save(data);
            return BackendResult.Ok();
        }
    }

    public LicenseCreationResult CreateLicenseKey(StaffAccount actor, int durationHours)
    {
        if (actor.Role != StaffRole.Owner)
            return new LicenseCreationResult { Error = "Only the owner can issue Premium activation keys." };
        if (durationHours is < 1 or > 8760)
            return new LicenseCreationResult { Error = "Duration must be between 1 hour and 365 days." };

        lock (_sync)
        {
            var data = Load();
            var key = GenerateLicenseKey();
            var record = new LicenseKeyRecord
            {
                KeyHash = HashText(NormalizeLicenseKey(key)),
                Last4 = key[^4..],
                DurationHours = durationHours,
                CreatedBy = actor.Username,
                CreatedUtc = DateTimeOffset.UtcNow,
                ExpiresUtc = DateTimeOffset.UtcNow.AddHours(durationHours)
            };
            data.LicenseKeys.Add(record);
            AddAudit(data, actor.Username, "Premium activation key created", $"{record.DurationLabel}; key ending {record.Last4}.");
            Save(data);
            return new LicenseCreationResult { Success = true, Key = record, PlaintextKey = key };
        }
    }

    public BackendResult RevokeLicenseKey(StaffAccount actor, LicenseKeyRecord key)
    {
        if (actor.Role != StaffRole.Owner)
            return BackendResult.Fail("Only the owner can revoke Premium activation keys.");
        lock (_sync)
        {
            var data = Load();
            var record = data.LicenseKeys.FirstOrDefault(k => k.Id == key.Id);
            if (record is null) return BackendResult.Fail("The key no longer exists.");
            if (record.RevokedUtc is not null) return BackendResult.Fail("The key is already revoked.");
            record.RevokedUtc = DateTimeOffset.UtcNow;
            AddAudit(data, actor.Username, "Premium activation key revoked", $"Key ending {record.Last4}.");
            Save(data);
            return BackendResult.Ok();
        }
    }

    public IReadOnlyList<LicenseKeyRecord> GetLicenseKeys()
    {
        lock (_sync)
        {
            return Load().LicenseKeys.OrderByDescending(k => k.CreatedUtc).ToList();
        }
    }

    public IReadOnlyList<AuditEntry> GetAudit(int limit = 200)
    {
        lock (_sync)
        {
            return Load().Audit.OrderByDescending(a => a.TimestampUtc).Take(limit).ToList();
        }
    }

    public string GetOrCreateInstallationId()
    {
        try
        {
            if (File.Exists(AppPaths.InstallationIdFile))
            {
                var existing = File.ReadAllText(AppPaths.InstallationIdFile).Trim();
                if (existing.Length is >= 8 and <= 64) return existing;
            }
            Directory.CreateDirectory(AppPaths.LocalDataDirectory);
            var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
            File.WriteAllText(AppPaths.InstallationIdFile, id);
            return id;
        }
        catch
        {
            return "unavailable";
        }
    }

    private static LocalBackendData Load()
    {
        try
        {
            if (!File.Exists(AppPaths.DevBackendFile)) return new LocalBackendData();
            var json = File.ReadAllText(AppPaths.DevBackendFile, Encoding.UTF8);
            return JsonSerializer.Deserialize<LocalBackendData>(json, JsonOptions) ?? new LocalBackendData();
        }
        catch
        {
            return new LocalBackendData();
        }
    }

    private static void Save(LocalBackendData data)
    {
        Directory.CreateDirectory(AppPaths.DevBackendDirectory);
        data.Audit = data.Audit.OrderByDescending(a => a.TimestampUtc).Take(500).OrderBy(a => a.TimestampUtc).ToList();
        var json = JsonSerializer.Serialize(data, JsonOptions);
        var temp = AppPaths.DevBackendFile + ".tmp";
        File.WriteAllText(temp, json, new UTF8Encoding(false));
        File.Move(temp, AppPaths.DevBackendFile, true);
    }

    private static void AddAudit(LocalBackendData data, string actor, string action, string detail)
    {
        data.Audit.Add(new AuditEntry
        {
            TimestampUtc = DateTimeOffset.UtcNow,
            Actor = actor,
            Action = action,
            Detail = detail
        });
    }

    private static string? ValidateUsername(string username)
    {
        if (username.Length is < 3 or > 32) return "Username must be 3 to 32 characters.";
        if (username.Any(c => !(char.IsLetterOrDigit(c) || c is '.' or '_' or '-')))
            return "Username may contain letters, digits, dot, underscore, and hyphen only.";
        return null;
    }

    private static string? ValidatePassword(string password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < 8)
            return "Password must be at least 8 characters.";
        if (password.Length > 200) return "Password is too long.";
        return null;
    }

    private static (string Hash, string Salt) HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Pbkdf2Iterations, HashAlgorithmName.SHA256, 32);
        return (Convert.ToBase64String(hash), Convert.ToBase64String(salt));
    }

    private static bool VerifyPassword(string password, string hashBase64, string saltBase64)
    {
        try
        {
            var salt = Convert.FromBase64String(saltBase64);
            var expected = Convert.FromBase64String(hashBase64);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, Pbkdf2Iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch
        {
            return false;
        }
    }

    private static string GenerateCode(int length)
    {
        var chars = new char[length];
        for (var i = 0; i < length; i++) chars[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
        return $"{new string(chars, 0, 4)}-{new string(chars, 4, 4)}";
    }

    private static string GenerateLicenseKey()
    {
        var groups = new string[4];
        for (var g = 0; g < groups.Length; g++)
        {
            var chars = new char[4];
            for (var i = 0; i < 4; i++) chars[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
            groups[g] = new string(chars);
        }
        return "WTX-" + string.Join("-", groups);
    }

    private static string NormalizeCode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        return new string(value.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
    }

    private static string NormalizeLicenseKey(string value)
        => new string(value.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    private static string HashText(string value)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    public static string RoleLabel(StaffRole role) => role switch
    {
        StaffRole.Owner => "Owner",
        StaffRole.Admin => "Admin",
        _ => "Reviewer"
    };
}
