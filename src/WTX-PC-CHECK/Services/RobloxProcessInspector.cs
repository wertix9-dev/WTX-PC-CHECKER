using System.Diagnostics;
using System.IO;
using WtxPcCheck.Models;

namespace WtxPcCheck.Services;

/// <summary>
/// Read-only inspection of the official Roblox client and its loaded modules.
/// Uses documented process/module enumeration only. It never reads or dumps process
/// memory, never injects code, and never interferes with anti-cheat software.
/// Windows only.
/// </summary>
public static class RobloxProcessInspector
{
    private static readonly string[] OfficialNames =
    [
        "RobloxPlayerBeta",
        "RobloxPlayer"
    ];

    public static IReadOnlyList<RobloxProcessCandidate> FindCandidates()
    {
        var results = new List<RobloxProcessCandidate>();
        Process[] processes;
        try
        {
            processes = Process.GetProcesses();
        }
        catch
        {
            return results;
        }

        foreach (var process in processes)
        {
            try
            {
                if (!OfficialNames.Any(n => process.ProcessName.Equals(n, StringComparison.OrdinalIgnoreCase)))
                    continue;

                string? path = null;
                try { path = process.MainModule?.FileName; } catch { }
                DateTime? start = null;
                try { start = process.StartTime; } catch { }

                SignatureInfo signature = SignatureInfo.NotChecked("No executable path was available for signature verification.");
                var looksOfficial = false;
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    signature = SignatureService.Verify(path);
                    var inRobloxFolder = path.Contains("Roblox", StringComparison.OrdinalIgnoreCase);
                    var signedByRoblox = signature.Subject?.Contains("Roblox", StringComparison.OrdinalIgnoreCase) == true;
                    looksOfficial = inRobloxFolder && (signedByRoblox || signature.IsValid);
                }

                results.Add(new RobloxProcessCandidate
                {
                    Name = process.ProcessName,
                    ProcessId = process.Id,
                    ExecutablePath = path,
                    StartTime = start,
                    Signature = signature,
                    LooksOfficial = looksOfficial
                });
            }
            catch
            {
                // Skip processes that cannot be read. Never escalate privileges.
            }
            finally
            {
                process.Dispose();
            }
        }

        return results
            .OrderByDescending(p => p.LooksOfficial)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static RobloxProcessInspectionResult Inspect(RobloxProcessCandidate candidate, CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.UtcNow;
        if (!OperatingSystem.IsWindows())
        {
            return new RobloxProcessInspectionResult
            {
                State = InspectorState.Unavailable,
                Message = "Process module inspection is Windows only. It is not implemented or verified on this platform.",
                Process = candidate,
                StartedUtc = started,
                CompletedUtc = DateTimeOffset.UtcNow
            };
        }

        Process process;
        try
        {
            process = Process.GetProcessById(candidate.ProcessId);
        }
        catch
        {
            return new RobloxProcessInspectionResult
            {
                State = InspectorState.Incomplete,
                Message = "The selected Roblox process is no longer running. It may have exited or restarted. No module data is reported.",
                Process = candidate,
                StartedUtc = started,
                CompletedUtc = DateTimeOffset.UtcNow
            };
        }

        using (process)
        {
            try
            {
                if (process.HasExited)
                {
                    return new RobloxProcessInspectionResult
                    {
                        State = InspectorState.Incomplete,
                        Message = "The selected Roblox process has exited. The inspection is incomplete.",
                        Process = candidate,
                        StartedUtc = started,
                        CompletedUtc = DateTimeOffset.UtcNow,
                        ProcessEnded = true
                    };
                }

                var startModules = EnumerateModules(process, cancellationToken, out var startPaths);

                var modules = new List<RobloxModuleInfo>();
                foreach (var module in startModules)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    modules.Add(BuildModuleInfo(module, cancellationToken));
                }

                // Revalidate process identity before finalizing so a restarted process or reused
                // process ID is not silently treated as the original.
                Process? revalidated = null;
                try
                {
                    revalidated = Process.GetProcessById(candidate.ProcessId);
                    if (revalidated.HasExited || revalidated.StartTime != candidate.StartTime)
                    {
                        return new RobloxProcessInspectionResult
                        {
                            State = InspectorState.Incomplete,
                            Message = "The Roblox process restarted during inspection. The process identity could not be confirmed, so results are marked incomplete.",
                            Process = candidate,
                            Modules = modules,
                            StartedUtc = started,
                            CompletedUtc = DateTimeOffset.UtcNow,
                            ProcessEnded = true
                        };
                    }

                    var endModules = EnumerateModules(revalidated, cancellationToken, out var endPaths);
                    var added = endPaths.Where(p => !startPaths.Contains(p)).ToList();
                    var removed = startPaths.Where(p => !endPaths.Contains(p)).ToList();

                    return new RobloxProcessInspectionResult
                    {
                        State = InspectorState.Completed,
                        Message = added.Count == 0 && removed.Count == 0
                            ? "Module inventory was captured at the start and end of inspection with no change detected."
                            : "The module inventory changed during inspection. Changes are review items, not proof of injection.",
                        Process = candidate,
                        Modules = modules,
                        ModulesAddedDuringInspection = added,
                        ModulesRemovedDuringInspection = removed,
                        ModuleCountAtStart = startPaths.Count,
                        ModuleCountAtEnd = endPaths.Count,
                        StartedUtc = started,
                        CompletedUtc = DateTimeOffset.UtcNow
                    };
                }
                finally
                {
                    revalidated?.Dispose();
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return new RobloxProcessInspectionResult
                {
                    State = InspectorState.Incomplete,
                    Message = "Windows denied access to this process's module list. WTX PC CHECKER does not elevate privileges or bypass access controls, so the inspection cannot continue.",
                    Process = candidate,
                    StartedUtc = started,
                    CompletedUtc = DateTimeOffset.UtcNow,
                    AccessDenied = true
                };
            }
            catch (Exception)
            {
                return new RobloxProcessInspectionResult
                {
                    State = InspectorState.Incomplete,
                    Message = "The process module list could not be read. The inspection is incomplete and no conclusion is drawn.",
                    Process = candidate,
                    StartedUtc = started,
                    CompletedUtc = DateTimeOffset.UtcNow
                };
            }
        }
    }

    private static List<ProcessModule> EnumerateModules(Process process, CancellationToken cancellationToken, out HashSet<string> paths)
    {
        var list = new List<ProcessModule>();
        paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ProcessModule module in process.Modules)
        {
            cancellationToken.ThrowIfCancellationRequested();
            list.Add(module);
            try { paths.Add(module.FileName); } catch { }
        }
        return list;
    }

    private static RobloxModuleInfo BuildModuleInfo(ProcessModule module, CancellationToken cancellationToken)
    {
        string path = string.Empty;
        try { path = module.FileName; } catch { }

        long size = 0;
        try { size = module.ModuleMemorySize; } catch { }
        if (size <= 0 && !string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            try { size = new FileInfo(path).Length; } catch { }
        }

        SignatureInfo signature = SignatureInfo.NotChecked("Signature verification requires a readable executable path.");
        string? hash = null;
        string? hashNote = null;
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            signature = SignatureService.Verify(path);
            long length;
            try { length = new FileInfo(path).Length; } catch { length = 0; }
            if (length > 0 && length <= HashService.MaxHashBytes)
            {
                var result = HashService.TryComputeSha256(path, length, cancellationToken);
                if (result.Success) hash = result.Sha256;
                else hashNote = result.Note;
            }
            else
            {
                hashNote = "Hash not computed because the file size could not be read or exceeds the limit.";
            }
        }

        var (review, reason) = ReviewLocation(path);

        return new RobloxModuleInfo
        {
            Name = SafeModuleName(module),
            Path = path,
            SizeBytes = size,
            Signature = signature,
            Sha256 = hash,
            HashNote = hashNote,
            IsReviewLocation = review,
            LocationReason = reason
        };
    }

    private static string SafeModuleName(ProcessModule module)
    {
        try { return module.ModuleName ?? "Unnamed module"; }
        catch { return "Unnamed module"; }
    }

    private static (bool review, string reason) ReviewLocation(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return (false, string.Empty);
        var temp = Path.GetTempPath();
        if (path.StartsWith(temp, StringComparison.OrdinalIgnoreCase))
            return (true, "The module was loaded from the temporary folder, which is unusual for a signed game component.");
        if (path.Contains("\\Downloads\\", StringComparison.OrdinalIgnoreCase))
            return (true, "The module is in a Downloads folder, which can indicate user-installed code.");
        if (path.Contains("\\AppData\\Local\\Temp", StringComparison.OrdinalIgnoreCase))
            return (true, "The module is in a per-user temporary folder, which is unusual for official components.");
        return (false, string.Empty);
    }
}
