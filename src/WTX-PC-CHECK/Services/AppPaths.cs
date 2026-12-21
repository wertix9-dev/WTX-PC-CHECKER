using System.IO;

namespace WtxPcCheck.Services;

public static class AppPaths
{
    public static string LocalDataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WTX PC CHECKER");

    public static string SettingsFile { get; } = Path.Combine(LocalDataDirectory, "settings.json");
    public static string UpdateStateFile { get; } = Path.Combine(LocalDataDirectory, "update-state.json");
    public static string DevBackendDirectory { get; } = Path.Combine(LocalDataDirectory, "dev-backend");
    public static string DevBackendFile { get; } = Path.Combine(DevBackendDirectory, "backend.json");
    public static string InstallationIdFile { get; } = Path.Combine(LocalDataDirectory, "installation-id.txt");
    public static string UpdateWorkDirectory { get; } = Path.Combine(Path.GetTempPath(), "WTX PC CHECKER", "updates");

    public static string ExecutablePath =>
        Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "WTX-PC-CHECKER.exe");
}
