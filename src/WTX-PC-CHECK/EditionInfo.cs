namespace WtxPcCheck;

/// <summary>
/// Single-edition product metadata. WTX PC CHECKER ships as one Premium edition.
/// All implemented features are available in this edition; there is no Free/paid comparison.
/// </summary>
public static class EditionInfo
{
    public const string Name = "Premium";
    public const string EditionLabel = "Premium Edition";
    public const string EditionTone = "Positive";
    public const string EditionDescription =
        "Premium includes Roblox-focused file checks, read-only Roblox process module inspection, single-use scan cases, " +
        "consented report review, owner-managed staff accounts and activation keys (local development mode), and updater configuration checks.";

    public const string BrandLine = "Made by WTX DEVELOPMENT";
    public const string DiscordInvite = "https://discord.gg/WPZXbbPV8Q";
    public const string PurchaseChannel = "#buy-here";
    public const string WebsiteStatus = "In Development";
    public const string PurchaseMessage =
        "Premium is arranged manually through the WTX Discord. Open the #buy-here channel or open a ticket to ask about Premium.";

    /// <summary>True when a real licensing backend has been configured for this build. Never faked.</summary>
    public const bool LicensingConfigured = false;
    /// <summary>True when a real signed update feed has been configured for this build. Never faked.</summary>
    public const bool UpdateFeedConfigured = false;
}
