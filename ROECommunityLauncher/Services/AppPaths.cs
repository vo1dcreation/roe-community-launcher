using System.Text;

namespace ROECommunityLauncher.Services;

public static class AppPaths
{
    public static string ConfigDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ROECommunityStarter");
    public static string SettingsFile => Path.Combine(ConfigDir, "settings.json");
    public static string ServerCacheFile => Path.Combine(ConfigDir, "servers.cache.json");
    public static string LogFile => Path.Combine(ConfigDir, "launcher.log");
    public static string Bundled(string name) => Path.Combine(AppContext.BaseDirectory, "Config", name);
    public static string DefaultInstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ring of Elysium");
}

public static class Log
{
    public static void Write(string message)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.ConfigDir);
            File.AppendAllText(AppPaths.LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}{Environment.NewLine}", Encoding.UTF8);
        }
        catch { /* Logging darf nie crashen */ }
    }
}
