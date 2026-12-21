# WTX PC CHECK

**Made by WTX DEVELOPMENT**

A defensive, local, **Roblox-focused** PC checker for Windows 10 and Windows 11 (x64).

- **One edition only: Premium.** Every implemented feature is available in this single build. There is no Free edition, no Free/Premium comparison, and no edition-specific build flag.
- **Discord:** <https://discord.gg/WPZXbbPV8Q> — Premium is arranged manually through the **#buy-here** channel. The app contains no checkout, payment processor, purchase bot, webhook, or ticket automation.
- **Website: In Development** (no website URL is invented).

> WTX PC CHECK is a review aid, not an antivirus replacement. A scan cannot detect every executor, script, injection method, or malware sample. A clean result does not prove a PC is clean. Findings such as *Suspicious indicator found* or *Review recommended* are not proof of cheating or malware.

## Current status (v1.4.0, Windows)

| Area | Status |
|---|---|
| Roblox installation / user-folder file checks | Implemented (local indicators, metadata, signatures, local hashes) |
| Roblox client signature/publisher checks in version folders | Implemented locally; **no signed version-aware reference hash list is configured** (reported as a Scan Integrity item) |
| Lua / Luau static context review | Implemented (text only, never executed; extension alone is never proof) |
| Roblox Process Inspector (read-only module enumeration) | Implemented on Windows; revalidates process identity; Win32 API only |
| Roblox-related Windows Prefetch metadata lookup | Implemented read-only (names/timestamps only; Prefetch is partial and may be disabled) |
| Windows Defender / security status | Implemented as a read-only integration where Windows exposes it |
| Single-use scan cases and scan codes | Implemented in **local development mode** (hashed codes, expiry, one use) |
| Consented participant scan + report delivery | Implemented in **local development mode** |
| Staff review (Expected / Needs Review / Reviewed + notes) | Implemented against the local store |
| Owner-managed staff accounts (Admin / Reviewer, revoke) | Implemented against the local store; role checks enforced in the local backend code |
| Premium activation keys (durations, revoke, hashed) | Implemented against the local store; plaintext shown once |
| Protected staff workspace sign-in | Implemented; there are **no default credentials** |
| Signed auto-updater | Existing updater retained; **update URL and signing certificate are placeholders**, so update checks are disabled until configured |
| Production licensing backend, MFA, remote authorization | **Not configured / not implemented in this build** — see “Local development mode” |
| Linux frontend | Existing Avalonia build (v1.2.0) is preserved; it does not include the new Windows-only staff/report/process features |

## Product flow

1. **First run on a PC:** the app asks the owner to create an owner account (no default password). The password is stored as a salted PBKDF2 hash in the local development store.
2. **Staff sign-in:** Owner, Admin, or Reviewer accounts sign in. Reviewer accounts can review reports; Owner/Admin accounts can create cases; only the Owner manages staff accounts and activation keys.
3. **Create a scan case:** the staff workspace creates a short-lived, single-use scan code. The code is shown once; only its hash is stored.
4. **Participant scan:** on the login screen the participant chooses **I have a scan code**, enters the code, and sees the exact scan scope, report fields, retention/deletion information, and limits **before** consenting. Nothing is collected before consent and **Start scan**.
5. **Scan:** only Roblox-related locations are scanned (Roblox installation/user folders; selected custom folders in staff mode), plus read-only process-module inspection when an official Roblox process is available. A cancelled, interrupted, or partially unreadable scan is marked **Incomplete** and is never called clean.
6. **Report and review:** the consented report is delivered to the local development store. Staff select the report, review each finding with its category, risk, confidence, evidence, and limitations, add a note, and mark it **Expected**, **Needs Review**, or **Reviewed**.

## Findings and categories

Findings keep cautious wording and are grouped as:

- **Confirmed Indicator** — a specific local indicator match (for example a known hash or recognized artifact). Still not absolute proof.
- **Suspicious** — review indicator with medium/high risk (for example an unexpected module in a writable/temporary folder).
- **Warning** — low-risk review item (unsigned file, unusual path, Lua context, Prefetch activity record, etc.).
- **Scan Integrity** — coverage limitation (for example: finding limit reached, missing version-aware reference, unavailable Prefetch data).
- **Unable to Check** — a check could not run (for example no accessible official Roblox process, access denied).

Review states are **Expected**, **Needs Review**, and **Reviewed**.

## What WTX PC CHECK never does

- It never executes scanned scripts, JARs, programs, or game files.
- It never inspects or dumps process memory, injects code, alters games, or interferes with anti-cheat.
- It never modifies, deletes, quarantines, or cleans files, registry entries, startup items, or system settings.
- It does not scan for or interact with unrelated personal documents; there is no full-drive preset in this build.
- There is no HWID or IP spoofing, no hidden driver, no kernel component, no stealth persistence, and no watchdog.
- It does not block Task Manager, antivirus tools, or the user’s ability to close the app.
- It does not silently elevate privileges. Protected locations simply appear as inaccessible coverage limitations.
- It does not upload scan data. There is no telemetry, analytics, advertising, cloud hash lookup, or crash reporting.

## Local development mode vs. production backend

No production backend, hosting, or signing infrastructure is configured in this build, and the app says so on the login screen and in the staff workspace.

**What is stored on this PC (local development mode):**

- `%LOCALAPPDATA%\WTX PC CHECKER\dev-backend\backend.json`
  - Staff accounts: username, role, PBKDF2 password hash + salt, timestamps, revocation state.
  - Scan cases: title, optional subject label, timestamps, hashed scan code, used/revoked state, linked report id.
  - Consented reports: case link, app/ruleset version, random local installation alias, coverage status, scope, categories, counts, finding details, inaccessible locations, timestamps, staff review state/notes.
  - Premium activation keys: hash, last 4 characters, duration, expiry, revocation/redemption state.
  - Short-lived audit log of staff actions (no passwords, plaintext codes, or plaintext keys).
- `%LOCALAPPDATA%\WTX PC CHECKER\installation-id.txt` — a random pseudonymous install alias used in reports. Delete it to reset the alias.
- `%LOCALAPPDATA%\WTX PC CHECKER\settings.json` — app preferences.

**Limits of local development mode (not production-ready):**

- No cross-device login, no central revocation, no server-side rate limiting, no MFA, no session heartbeat, and no remote report retention policy.
- Data is stored in local JSON on this PC (not encrypted at rest); the local file is readable by anyone with access to the user profile.
- Authorization is enforced by the local backend code and owner-only UI, not by a remote server. Hiding a screen is not treated as access control.
- Short scan codes are hashed, but as low-entropy codes they are only appropriate for short-lived local cases. A production backend must add server-side rate limits and stronger authentication.
- **Production requirements:** authenticated server API, role-based authorization on every operation, MFA where supported, secure server-side storage, one-way hashing of redeemable keys, protected audit logging, deletion/retention workflow, HTTPS, and minimal disclosed licensing data. Purchases remain manual through Discord `#buy-here`.

The code is structured so the local implementation can be replaced by a server implementation with the same operations (`LocalStaffBackend`).

## Update verification

The existing updater remains in place and verifies a signed release manifest, Authenticode signature, SHA-256, and rollback before replacing the running app. In this build:

- `AppInfo.UpdateManifestUrl` is still a placeholder (`updates.example.invalid`).
- The signing certificate thumbprint and publisher configuration are placeholders.
- Therefore update checks are disabled and no signature verification is faked.

To enable updates, the maintainer must configure a real HTTPS manifest URL, the Authenticode certificate pin (SHA-256 thumbprint), and the expected publisher, then publish a signed EXE and matching manifest.

## Roblox Process Inspector (Windows only)

- Identifies the official Roblox client using executable path, metadata, and signature, not just the process name.
- Enumerates loaded modules read-only with documented Win32 APIs.
- Shows module name, path, size, signature/publisher, and local hash where available.
- Revalidates process identity before finalizing and compares module inventories at start and end; added/removed modules are review items, not proof of injection.
- If Windows denies access, the process ends, or inspection fails, the check is marked **Incomplete** or **Unable to Check** with a reason. No elevation or access-control bypass is attempted.
- Ordinary module enumeration may not show every form of injected or manually mapped code.

## Architecture and Rust decision

- The existing **C# / .NET 10 / WPF** Windows architecture was retained. No Rust component was introduced.
- Reasons: the UI and scan engine already work and are released; no measured performance bottleneck justified replacing them; and the required safety constraints (no memory inspection, no drivers, no injection) are already satisfied by the existing read-only scanner.
- The scanner remains synchronous per file with optional parallel workers in the engine request, and large scans report progress without blocking the UI. No performance claim is made without measurement.
- A Rust migration would risk breaking existing features and releases without measured evidence. It was therefore intentionally not performed.

## Build

Requirements: .NET 10 SDK on Windows.

```powershell
# From the repository root
dotnet publish .\src\WTX-PC-CHECK\WTX-PC-CHECK.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false `
  -o .\publish
```

Or use the helper script (single Premium build):

```powershell
.\build.ps1 -Dotnet "C:\path\to\dotnet.exe" -SelfTest
```

Expected output: `publish\WTX-PC-CHECKER.exe`.

Built-in self-test:

```powershell
.\publish\WTX-PC-CHECKER.exe --self-test
```

## Linux

The existing Avalonia Linux frontend and the v1.2.0 Linux packages are preserved in `src/WTX-PC-CHECK.Linux`, `publish/linux/packages`, and [README-Linux.md](README-Linux.md). The new Premium staff flow, single-use scan codes, consented report review, local development backend, Windows Prefetch lookup, and Windows-only Roblox Process Inspector are **not part of the Linux build**. Windows-only features are labeled as such in the app.

## Repository

- Source: <https://github.com/wertix9-dev/WTX-ROBLOX-PC-CHECKER>
- Releases: <https://github.com/wertix9-dev/WTX-ROBLOX-PC-CHECKER/releases>

## Known limitations and unresolved risks

- No production backend, MFA, remote licensing, or hosted report review is deployed.
- No signed update feed or signing certificate is configured.
- No signed version-aware Roblox reference hash list is configured; client checks compare local signatures/publishers only.
- Windows Prefetch may be disabled or unreadable; it is a partial execution record and not a full history.
- Process module enumeration may miss manually mapped code; access can be denied.
- Native Windows folder picker chrome follows the Windows display language even when the app UI is English.
- Older preview images in `docs/previews` may show earlier interface versions; they are not part of the current build flow.
- No software can be made completely free of security weaknesses. The threat model assumes the local Windows user account is trusted; local development data is not encrypted at rest.
