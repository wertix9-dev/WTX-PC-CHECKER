using System.IO;

namespace WtxPcCheck.Services;

public sealed class RobloxActivityRecord
{
    public string Name { get; init; } = string.Empty;
    public string Path { get; init; } = string.Empty;
    public DateTime LastWriteUtc { get; init; }
}

public sealed class RobloxActivityResult
{
    public bool Accessible { get; init; }
    public string Limitation { get; init; } = string.Empty;
    public List<RobloxActivityRecord> Records { get; init; } = [];
}

/// <summary>
/// Read-only lookup of Windows Prefetch file metadata for Roblox-related executable names.
/// Prefetch files are never parsed, modified, or executed; only names and timestamps are read.
/// </summary>
public static class RobloxActivityService
{
    private static readonly string[] FixedTokens =
    [
        "roblox", "robloxplayer", "robloxstudio", "bloxstrap", "rbx"
    ];

    public static RobloxActivityResult Query(IEnumerable<string> extraTokens)
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Prefetch");

        if (!Directory.Exists(directory))
        {
            return new RobloxActivityResult
            {
                Accessible = false,
                Limitation = "The Windows Prefetch folder is not available. Prefetch may be disabled, or this Windows installation does not expose it."
            };
        }

        try
        {
            var files = Directory.EnumerateFiles(directory, "*.pf").ToList();
            if (files.Count == 0)
            {
                return new RobloxActivityResult
                {
                    Accessible = false,
                    Limitation = "No Windows Prefetch files could be read. Prefetch may be disabled, or access was denied."
                };
            }

            var tokens = FixedTokens
                .Concat(extraTokens)
                .Where(t => !string.IsNullOrWhiteSpace(t) && t.Length >= 4)
                .Select(t => t.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var records = new List<RobloxActivityRecord>();
            foreach (var file in files)
            {
                var name = Path.GetFileName(file);
                if (!tokens.Any(t => name.Contains(t, StringComparison.OrdinalIgnoreCase))) continue;
                DateTime modified;
                try
                {
                    modified = File.GetLastWriteTimeUtc(file);
                }
                catch
                {
                    continue;
                }
                records.Add(new RobloxActivityRecord { Name = name, Path = file, LastWriteUtc = modified });
            }

            return new RobloxActivityResult
            {
                Accessible = true,
                Records = records.OrderByDescending(r => r.LastWriteUtc).Take(40).ToList()
            };
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            return new RobloxActivityResult
            {
                Accessible = false,
                Limitation = $"Windows Prefetch could not be read ({ex.GetType().Name}). Administrator access may be required for this read-only check."
            };
        }
    }
}
