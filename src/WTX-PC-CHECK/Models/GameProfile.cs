namespace WtxPcCheck.Models;

public enum GameProfileStatus
{
    Supported,
    Limited,
    Experimental,
    Unavailable
}

/// <summary>
/// A configurable game scan profile. A profile is only marked Supported when this build
/// performs game-relevant checks for it. Candidate titles without configured rules are
/// shown honestly as Limited or Unavailable.
/// </summary>
public sealed class GameProfile : ObservableObject
{
    private bool _isEnabled;

    public required string Key { get; init; }
    public required string Title { get; init; }
    public required string Category { get; init; }
    public required string Platform { get; init; }
    public required string Initials { get; init; }
    public required GameProfileStatus Status { get; init; }
    public required string Rationale { get; init; }
    public required string DetectionsSummary { get; init; }
    public string[] KnownFolderHints { get; init; } = [];

    public bool IsSupported => Status is GameProfileStatus.Supported or GameProfileStatus.Experimental;

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (!IsSupported) return;
            SetProperty(ref _isEnabled, value);
        }
    }

    public string StatusLabel => Status switch
    {
        GameProfileStatus.Supported => "Supported",
        GameProfileStatus.Limited => "Limited",
        GameProfileStatus.Experimental => "Experimental",
        _ => "Unavailable"
    };

    public string StatusTone => Status switch
    {
        GameProfileStatus.Supported => "Positive",
        GameProfileStatus.Limited => "Warning",
        GameProfileStatus.Experimental => "Warning",
        _ => "Neutral"
    };
}
