using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using WtxPcCheck.Models;

namespace WtxPcCheck.Services;

/// <summary>
/// Read-only discovery of temporary files for the PC Cleaner preview, plus an explicit
/// recycle-bin action for user-confirmed files only. It never silently deletes anything,
/// never touches system, personal, or game files outside the temporary folder, and does
/// no automatic cleanup.
/// </summary>
public static class PcCleanerService
{
    private const int MaxCandidates = 500;
    private static readonly TimeSpan MinimumAge = TimeSpan.FromHours(24);

    public static CleanerScanResult Scan(CancellationToken cancellationToken)
    {
        var result = new List<CleanerCandidate>();
        long total = 0;
        var inaccessible = 0;
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Path.GetTempPath()
        };
        var windowsTemp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp");
        if (Directory.Exists(windowsTemp)) roots.Add(windowsTemp);

        var currentProcessPath = Environment.ProcessPath;

        foreach (var root in roots)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(root, "*", new EnumerationOptions
                {
                    RecurseSubdirectories = false,
                    IgnoreInaccessible = true,
                    AttributesToSkip = 0
                });
            }
            catch
            {
                inaccessible++;
                continue;
            }

            try
            {
                foreach (var file in files)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (result.Count >= MaxCandidates) break;
                    try
                    {
                        var info = new FileInfo(file);
                        if (!info.Exists) continue;
                        if (info.Attributes.HasFlag(FileAttributes.Directory)) continue;
                        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                        if (info.Attributes.HasFlag(FileAttributes.System)) continue;
                        if (info.Length <= 0) continue;
                        if (DateTime.UtcNow - info.LastWriteTimeUtc < MinimumAge) continue;
                        if (!string.IsNullOrEmpty(currentProcessPath) &&
                            string.Equals(info.FullName, currentProcessPath, StringComparison.OrdinalIgnoreCase))
                            continue;

                        result.Add(new CleanerCandidate
                        {
                            Path = info.FullName,
                            Name = info.Name,
                            SizeBytes = info.Length,
                            ModifiedUtc = info.LastWriteTimeUtc,
                            Category = "Temporary file",
                            Reason = "Located in a Windows or user temporary folder and older than 24 hours. Temporary files are safe to remove only if no program is using them."
                        });
                        total += info.Length;
                    }
                    catch
                    {
                        inaccessible++;
                    }
                }
            }
            catch
            {
                inaccessible++;
            }
        }

        var note = result.Count >= MaxCandidates
            ? $"The preview is capped at {MaxCandidates} files. Total size shown is for the listed files only."
            : "Only temporary-folder files older than 24 hours are listed. Nothing has been removed.";

        return new CleanerScanResult
        {
            Candidates = result.OrderByDescending(c => c.SizeBytes).ToList(),
            TotalBytes = total,
            InaccessibleCount = inaccessible,
            Note = note
        };
    }

    /// <summary>
    /// Sends the explicitly confirmed files to the Recycle Bin. Returns the number moved.
    /// Only files inside a temporary folder are allowed.
    /// </summary>
    public static (int moved, int failed, string note) Recycle(IEnumerable<string> paths)
    {
        if (!OperatingSystem.IsWindows())
            return (0, 0, "Recycle-bin cleanup is Windows only.");

        int moved = 0, failed = 0;
        var tempRoots = new[]
        {
            Path.GetTempPath(),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp")
        };

        foreach (var path in paths)
        {
            bool allowed = tempRoots.Any(root =>
                !string.IsNullOrWhiteSpace(root) &&
                Path.GetFullPath(path).StartsWith(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase));
            if (!allowed || !File.Exists(path))
            {
                failed++;
                continue;
            }

            if (RecycleFile(path)) moved++;
            else failed++;
        }

        var note = moved == 0 && failed == 0
            ? "No files were selected."
            : $"{moved} file(s) moved to the Recycle Bin, {failed} could not be moved (locked, missing, or not permitted).";
        return (moved, failed, note);
    }

    private static bool RecycleFile(string path)
    {
        try
        {
            var operation = new ShFileOpStruct
            {
                wFunc = FoDelete,
                pFrom = path + '\0' + '\0',
                fFlags = FofAllowUndo | FofNoConfirmation | FofSilent | FofNoErrorUi
            };
            var result = SHFileOperation(ref operation);
            return result == 0 && !operation.fAnyOperationsAborted;
        }
        catch
        {
            return false;
        }
    }

    private const uint FoDelete = 0x0003;
    private const ushort FofSilent = 0x0004;
    private const ushort FofNoConfirmation = 0x0010;
    private const ushort FofAllowUndo = 0x0040;
    private const ushort FofNoErrorUi = 0x0400;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileOpStruct
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref ShFileOpStruct lpFileOp);
}
