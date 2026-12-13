using WtxPcCheck.Models;

namespace WtxPcCheck.Services;

/// <summary>
/// Configurable catalog of game scan profiles. Only Roblox and Minecraft perform
/// game-specific local checks in this build. All other titles are listed as Limited or
/// Unavailable so the app never implies detection coverage that does not exist.
/// </summary>
public static class GameProfileCatalog
{
    public static IReadOnlyList<GameProfile> Create()
    {
        return
        [
            new GameProfile
            {
                Key = "roblox",
                Title = "Roblox",
                Category = "Sandbox",
                Platform = "Windows",
                Initials = "RB",
                Status = GameProfileStatus.Supported,
                Rationale = "Uses documented local file and metadata checks for configured executor indicators, static Lua review, optional deep Roblox component checks, and read-only module inspection.",
                DetectionsSummary = "Executor name/folder indicators, Lua script review, unsigned Roblox components, read-only process module review.",
                KnownFolderHints = ["%LOCALAPPDATA%\\Roblox", "%USERPROFILE%\\Roblox"],
                IsEnabled = true
            },
            new GameProfile
            {
                Key = "minecraft",
                Title = "Minecraft",
                Category = "Sandbox",
                Platform = "Windows, Linux (shared core)",
                Initials = "MC",
                Status = GameProfileStatus.Supported,
                Rationale = "Inspects supported JAR/mod folders as ZIP metadata without running anything, and compares metadata and entry names against configured cheat-client indicators.",
                DetectionsSummary = "Static JAR/mod archive review, mod loader metadata, known cheat-client name/metadata indicators.",
                KnownFolderHints = ["%APPDATA%\\.minecraft", "%APPDATA%\\PrismLauncher\\instances"],
                IsEnabled = true
            },
            new GameProfile
            {
                Key = "fortnite",
                Title = "Fortnite",
                Category = "Competitive PvP",
                Platform = "Windows",
                Initials = "FN",
                Status = GameProfileStatus.Limited,
                Rationale = "No Fortnite-specific detection rules are configured in this build. You can still add the game folder for generic suspicious-file review, but no game-specific verdict is produced.",
                DetectionsSummary = "Generic local file review only; no Fortnite-specific indicators configured.",
                KnownFolderHints = ["%LOCALAPPDATA%\\FortniteGame", "C:\\Program Files\\Epic Games"]
            },
            new GameProfile
            {
                Key = "gta5",
                Title = "Grand Theft Auto V",
                Category = "Other",
                Platform = "Windows",
                Initials = "GT",
                Status = GameProfileStatus.Limited,
                Rationale = "No GTA V-specific rules are configured in this build. The GTA Online and GTA RP profiles are separate entries so rules can be added without sharing generic filename rules.",
                DetectionsSummary = "Generic local file review only; no GTA V-specific indicators configured."
            },
            new GameProfile
            {
                Key = "gta-online",
                Title = "GTA Online",
                Category = "Competitive PvP",
                Platform = "Windows",
                Initials = "GO",
                Status = GameProfileStatus.Limited,
                Rationale = "No GTA Online-specific rules are configured in this build.",
                DetectionsSummary = "Generic local file review only; no GTA Online-specific indicators configured."
            },
            new GameProfile
            {
                Key = "gta-rp",
                Title = "GTA RP",
                Category = "Other",
                Platform = "Windows",
                Initials = "RP",
                Status = GameProfileStatus.Limited,
                Rationale = "No GTA RP-specific rules are configured in this build. Server-specific mod menus are not detectable from a generic list.",
                DetectionsSummary = "Generic local file review only; no GTA RP-specific indicators configured."
            },
            new GameProfile
            {
                Key = "rust",
                Title = "Rust",
                Category = "Survival",
                Platform = "Windows",
                Initials = "RU",
                Status = GameProfileStatus.Limited,
                Rationale = "No Rust-specific rules are configured in this build.",
                DetectionsSummary = "Generic local file review only; no Rust-specific indicators configured."
            },
            new GameProfile
            {
                Key = "dbd",
                Title = "Dead by Daylight",
                Category = "Survival",
                Platform = "Windows",
                Initials = "DB",
                Status = GameProfileStatus.Limited,
                Rationale = "No Dead by Daylight-specific rules are configured in this build.",
                DetectionsSummary = "Generic local file review only; no Dead by Daylight-specific indicators configured."
            },
            new GameProfile
            {
                Key = "valorant",
                Title = "VALORANT",
                Category = "Competitive PvP",
                Platform = "Windows",
                Initials = "VA",
                Status = GameProfileStatus.Limited,
                Rationale = "No VALORANT-specific rules are configured in this build. WTX PC CHECKER never interferes with anti-cheat software.",
                DetectionsSummary = "Generic local file review only; no VALORANT-specific indicators configured."
            },
            new GameProfile
            {
                Key = "cs2",
                Title = "Counter-Strike 2",
                Category = "Competitive PvP",
                Platform = "Windows",
                Initials = "CS",
                Status = GameProfileStatus.Limited,
                Rationale = "No Counter-Strike 2-specific rules are configured in this build.",
                DetectionsSummary = "Generic local file review only; no CS2-specific indicators configured."
            },
            new GameProfile
            {
                Key = "apex",
                Title = "Apex Legends",
                Category = "Competitive PvP",
                Platform = "Windows",
                Initials = "AP",
                Status = GameProfileStatus.Limited,
                Rationale = "No Apex Legends-specific rules are configured in this build.",
                DetectionsSummary = "Generic local file review only; no Apex-specific indicators configured."
            },
            new GameProfile
            {
                Key = "pubg",
                Title = "PUBG: Battlegrounds",
                Category = "Competitive PvP",
                Platform = "Windows",
                Initials = "PU",
                Status = GameProfileStatus.Limited,
                Rationale = "No PUBG-specific rules are configured in this build.",
                DetectionsSummary = "Generic local file review only; no PUBG-specific indicators configured."
            },
            new GameProfile
            {
                Key = "r6",
                Title = "Rainbow Six Siege",
                Category = "Competitive PvP",
                Platform = "Windows",
                Initials = "R6",
                Status = GameProfileStatus.Limited,
                Rationale = "No Rainbow Six Siege-specific rules are configured in this build.",
                DetectionsSummary = "Generic local file review only; no Siege-specific indicators configured."
            },
            new GameProfile
            {
                Key = "tarkov",
                Title = "Escape from Tarkov",
                Category = "Survival",
                Platform = "Windows",
                Initials = "EF",
                Status = GameProfileStatus.Limited,
                Rationale = "No Escape from Tarkov-specific rules are configured in this build.",
                DetectionsSummary = "Generic local file review only; no Tarkov-specific indicators configured."
            },
            new GameProfile
            {
                Key = "warzone",
                Title = "Call of Duty: Warzone",
                Category = "Competitive PvP",
                Platform = "Windows",
                Initials = "WZ",
                Status = GameProfileStatus.Limited,
                Rationale = "No Warzone-specific rules are configured in this build.",
                DetectionsSummary = "Generic local file review only; no Warzone-specific indicators configured."
            },
            new GameProfile
            {
                Key = "overwatch2",
                Title = "Overwatch 2",
                Category = "Competitive PvP",
                Platform = "Windows",
                Initials = "OW",
                Status = GameProfileStatus.Limited,
                Rationale = "No Overwatch 2-specific rules are configured in this build.",
                DetectionsSummary = "Generic local file review only; no Overwatch 2-specific indicators configured."
            },
            new GameProfile
            {
                Key = "thefinals",
                Title = "The Finals",
                Category = "Competitive PvP",
                Platform = "Windows",
                Initials = "TF",
                Status = GameProfileStatus.Limited,
                Rationale = "No The Finals-specific rules are configured in this build.",
                DetectionsSummary = "Generic local file review only; no The Finals-specific indicators configured."
            }
        ];
    }
}
