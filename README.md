![C#](https://img.shields.io/badge/C%23-.NET%2010-512BD4?style=flat-square&logo=dotnet)
![Windows](https://img.shields.io/badge/Windows-10%2022H2%20%7C%2011-0078D4?style=flat-square&logo=windows)
![Linux](https://img.shields.io/badge/Linux-x64%20%7C%20Bazzite%20%7C%20Kali-FCC624?style=flat-square&logo=linux&logoColor=111111)
![Avalonia](https://img.shields.io/badge/UI-Avalonia%20%2B%20WPF-8B44AC?style=flat-square)
![English UI](https://img.shields.io/badge/UI%20language-English-2FD4C4?style=flat-square)

# WTX PC CHECKER

**Made by WTX DEVELOPMENT**

[![Download WTX PC CHECKER](https://img.shields.io/badge/Download-Windows%20EXE-111111?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/wertix9-dev/WTX-PC-CHECKER/releases/latest/download/WTX-PC-CHECKER.exe)

WTX PC CHECKER is a defensive, local PC checker for gaming-related suspicious indicators and malware warnings. It ships as **one Premium edition**; every implemented check is available in it.

- Discord: <https://discord.gg/WPZXbbPV8Q> — Premium is arranged manually through the **#buy-here** channel.
- Website: **In Development**
- GitHub repository: <https://github.com/wertix9-dev/WTX-PC-CHECKER>

The application is built with C#, .NET 10, WPF on Windows, and Avalonia on Linux. It does not execute, modify, delete (outside the explicit PC Cleaner recycle action), move, or quarantine scanned files, and it never guarantees that a PC is clean.

## Screenshots

![Dashboard](docs/previews/windows-dashboard.png)

![Game Scan Profiles](docs/previews/windows-profiles.png)

![Roblox Process Inspector](docs/previews/windows-inspector.png)

![Cybersecurity Center](docs/previews/windows-security.png)

![PC Cleaner](docs/previews/windows-cleaner.png)

## What this build actually implements

| Area | Status |
|---|---|
| Roblox file checks (name, folder, signature, optional hash, static Lua) | Implemented |
| Roblox Process Inspector (read-only module enumeration, Windows only) | Implemented |
| Minecraft JAR/mod static review | Implemented |
| Full-drive / multi-folder scanning | Implemented |
| Windows Security, firewall, Windows Update status | Implemented |
| Malware/RAT indicators via local rules + Microsoft Defender | Implemented |
| Findings review states (Expected / Needs review / Not relevant) | Implemented |
| Local report export (explicit user action) | Implemented |
| Opt-in scan history (summary only, off by default) | Implemented |
| PC Cleaner preview + confirmed Recycle Bin action | Implemented |
| Cybersecurity Center and privacy guidance | Implemented |
| Game Scan Profiles catalog with honest support status | Implemented (only Roblox/Minecraft marked Supported) |
| Signed update verification | Implemented; update feed **not configured** |
| Premium license server / Developer Panel backend | **Not configured** (no backend, auth, or hosting bundled) |

Only **Roblox** and **Minecraft** profiles are marked **Supported** because only they perform game-specific local checks in this build. All other game profiles are marked **Limited**: they are listed for transparency and can be reviewed with generic local file checks, but no game-specific detection rules are configured. The app never claims reliable detection for them.

## Safety and scope

- Scanning is read-only. The only file-changing feature is the PC Cleaner, which only moves files you explicitly select from the temporary folder to the Recycle Bin after confirmation.
- The Roblox Process Inspector enumerates loaded module names and paths only. It never reads or dumps process memory, never injects code, and never interferes with anti-cheat software.
- Findings use cautious language: **Suspicious indicator found**, **Review recommended**, and **No known indicators found**. A `.lua` or `.jar` extension, unsigned status, unusual name, or unfamiliar folder is never proof of malware or cheating.
- No HWID/IP spoofing, anti-cheat evasion, hidden drivers, kernel tools, or stealth components.
- A clean result never proves a PC is malware-free, and the app never claims it cannot be bypassed.

## Security, privacy, and licensing

- File contents, paths, hashes, process details, and results stay on the device.
- No analytics, telemetry, advertising trackers, or hidden background collection.
- Scan history is **off by default**. When you enable it, only a summary (time, counts, coverage, categories) is written locally to `%LOCALAPPDATA%\WTX PC CHECKER\scan-history.json`. File names, paths, hashes, and finding details are never written to history.
- Reports are written only to a location you choose, only after you click **Export local report**.
- Licensing is **not configured** in this build. There is no license server, no payment processing, no purchase bot, and no device fingerprint collected. Premium is handled manually through Discord.
- The Developer Panel is intentionally unavailable rather than simulated, because no authenticated backend with role-based access and MFA is configured. No default admin credentials exist.
- The app never stores admin credentials, signing keys, or service secrets in the executable or repository.

## Updater

The updater rejects unsigned, tampered, or unexpected packages: it verifies the manifest hash **and** requires a valid Authenticode signature from a pinned certificate thumbprint before staging an update, and it asks before restarting. The update feed in this build is still a placeholder (`AppInfo.UpdateManifestUrl` / `UpdateSignerThumbprint`), so automatic update checks report **Not configured** and the app continues offline. To enable updates the maintainer must publish a signed EXE, host a real HTTPS manifest, and set the pinned thumbprint. Signature verification is not faked.

## Architecture / Rust decision

The project remains C#/.NET. The existing WPF (Windows) and Avalonia (Linux) frontends are preserved, and the shared scanner core is reused. No component was rewritten in Rust: there was no measured bottleneck that justified replacing the working architecture, and a rewrite would have risked the existing release builds. No unsafe memory inspection, kernel driver, or anti-cheat interaction was introduced.

## Build from source

Requirements:

- Windows 10 version 22H2 or Windows 11, x64 for the Windows client
- .NET 10 SDK (the repository includes a `global.json` that requires a 10.x SDK)

From the repository root:

```powershell
.\build.ps1
```

Or directly:

```powershell
dotnet publish .\src\WTX-PC-CHECK\WTX-PC-CHECK.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false -o .\publish
```

Output (self-contained single file, version 1.3.0):

`publish\WTX-PC-CHECKER.exe`

Run the built-in self-test:

```powershell
.\publish\WTX-PC-CHECKER.exe --self-test selftest.txt
```

### Linux client

The Avalonia Linux frontend is preserved in `src/WTX-PC-CHECK.Linux` and shares the scanner core. See [README-Linux.md](README-Linux.md) for Linux packaging. Linux does not implement the Windows-only Roblox Process Inspector or PC Cleaner recycle action.

## Navigation

The Windows client includes: **Dashboard**, **Roblox PC Check**, **Minecraft PC Check**, **Full PC Check**, **Game Scan Profiles**, **Roblox Process Inspector**, **Cybersecurity Center**, **PC Cleaner**, **Settings**, and **About**.

- **Quick Check**, **Gaming Check**, and **Full Check** presets are available on the dashboard.
- A category selector, drive/folder selection, and a scope summary are shown before a scan begins.
- A privacy confirmation appears before every scan.
- Cancelled or interrupted scans are marked **Incomplete** and never described as clean.

## Detection limits

- WTX PC CHECKER is not an antivirus replacement. It reports explainable local indicators, not verdicts.
- Name, folder, signature, and metadata matches can flag legitimate software. Executors and cheat clients can be renamed, packed, or missed entirely.
- Lua analysis is a shallow static text search; obfuscation can hide behavior.
- JAR analysis inspects metadata and entry names only, not executed bytecode. Encrypted or over-limit archives may not be checked.
- Files that are locked, encrypted, cloud-only, inside reparse-point folders, or blocked by permissions may not be inspected.
- Ordinary module enumeration may not reveal every possible form of injected code.
- Windows Update classification and Defender detail visibility depend on what Windows exposes to a non-elevated process.

## License

Copyright (c) 2026 WTX DEVELOPMENT. For defensive review only.
