using System.Text;

namespace ROECommunityLauncher.Services;

public static class AppPaths
{
    public static string ConfigDir => Path.Combine(UiTestMode.Active ? UiTestMode.AppDataDir : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ROECommunityStarter");
    public static string SettingsFile => Path.Combine(ConfigDir, "settings.json");
    public static string ServerCacheFile => Path.Combine(ConfigDir, "servers.cache.json");
    public static string LogFile => Path.Combine(ConfigDir, "launcher.log");
    public static string Bundled(string name) => Path.Combine(AppContext.BaseDirectory, "Config", name);
    public static string DefaultInstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ring of Elysium");
}

public static class Log
{
    private const long MaxBytes = 2 * 1024 * 1024;
    private static readonly object Gate = new();

    /// <summary>Hängt eine Zeile an launcher.log an. Ab 2 MB wird die Datei zu launcher.old.log (eine Vorgängerdatei), damit sie nicht unbegrenzt wächst.</summary>
    public static void Write(string message)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.ConfigDir);
                var file = new FileInfo(AppPaths.LogFile);
                if (file.Exists && file.Length > MaxBytes)
                    File.Move(file.FullName, Path.ChangeExtension(file.FullName, ".old.log"), true);
                File.AppendAllText(AppPaths.LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}{Environment.NewLine}", Encoding.UTF8);
            }
            catch { /* Logging darf nie crashen */ }
        }
    }
}
