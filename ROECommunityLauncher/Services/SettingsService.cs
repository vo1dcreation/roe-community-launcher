using System.Text.Json;
using ROECommunityLauncher.Models;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

public static class SettingsService
{
    public static UserSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
                return JsonSerializer.Deserialize<UserSettings>(File.ReadAllText(AppPaths.SettingsFile), Json.Options) ?? new();
        }
        catch (Exception ex) { Log.Write("Settings laden: " + ex); SafeIo.KeepBad(AppPaths.SettingsFile); }
        return new();
    }

    public static void Save(UserSettings s)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.ConfigDir);
            var tmp = AppPaths.SettingsFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(s, Json.Options));
            File.Move(tmp, AppPaths.SettingsFile, true);
        }
        catch (Exception ex) { Log.Write("Settings speichern: " + ex); }
    }

    public static LauncherConfig LoadConfig()
    {
        try
        {
            var p = AppPaths.Bundled("launcher.json");
            if (File.Exists(p))
                return JsonSerializer.Deserialize<LauncherConfig>(File.ReadAllText(p), Json.Options) ?? new();
        }
        catch (Exception ex) { Log.Write("launcher.json: " + ex); }
        return new();
    }
}
