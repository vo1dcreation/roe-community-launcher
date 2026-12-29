using Microsoft.Win32;
using ROECommunityLauncher.Models;

namespace ROECommunityLauncher.Services;

/// <summary>Stand der Startoption von Ring of Elysium in Steam.</summary>
public enum SteamLaunchSetup { NoSteam, Missing, Ours, Other }

public static class SteamLocator
{
    /// <summary>
    /// Liest (nur lesend) die Startoptionen des Spiels aus Steam\userdata\*\config\localconfig.vdf.
    /// "Ours": eine Option ruft genau diesen Launcher mit <paramref name="marker"/> auf. Steam schreibt Änderungen teils erst beim Beenden.
    /// </summary>
    public static (SteamLaunchSetup State, string Current) LaunchOptionState(int appId, string exePath, string marker)
    {
        if (UiTestMode.Active) return (SteamLaunchSetup.NoSteam, "");
        var steam = GetSteamPath();
        if (steam == null) return (SteamLaunchSetup.NoSteam, "");
        var other = "";
        try
        {
            var userdata = Path.Combine(steam, "userdata");
            if (!Directory.Exists(userdata)) return (SteamLaunchSetup.Missing, "");
            foreach (var dir in Directory.EnumerateDirectories(userdata))
            {
                var f = Path.Combine(dir, "config", "localconfig.vdf");
                try
                {
                    if (!File.Exists(f) || new FileInfo(f).Length > 64L * 1024 * 1024) continue;
                    var opt = VdfReader.Parse(File.ReadAllText(f))["UserLocalConfigStore"]?["Software"]?["Valve"]?["Steam"]?["apps"]?[appId.ToString()]?["LaunchOptions"]?.Value;
                    if (string.IsNullOrWhiteSpace(opt)) continue;
                    if (opt.Contains(exePath, StringComparison.OrdinalIgnoreCase) && opt.Contains(marker, StringComparison.OrdinalIgnoreCase))
                        return (SteamLaunchSetup.Ours, opt);
                    other = opt;
                }
                catch (Exception ex) { Log.Write("localconfig.vdf: " + ex.Message); }
            }
        }
        catch (Exception ex) { Log.Write("steam userdata: " + ex.Message); }
        return other != "" ? (SteamLaunchSetup.Other, other) : (SteamLaunchSetup.Missing, "");
    }

    public static string? GetSteamPath()
    {
        var candidates = new List<string?>
        {
            ReadReg(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
            ReadReg(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
            ReadReg(Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam")
        };
        foreach (var c in candidates)
        {
            if (string.IsNullOrWhiteSpace(c)) continue;
            try
            {
                var full = Path.GetFullPath(c); // wandelt "c:/program files (x86)/steam" um
                if (Directory.Exists(full)) return full;
            }
            catch { }
        }
        return null;
    }

    private static string? ReadReg(RegistryKey root, string sub, string name)
    {
        try { using var k = root.OpenSubKey(sub); return k?.GetValue(name) as string; }
        catch { return null; }
    }

    /// <summary>Alle Steam-Bibliotheken (Hauptordner + libraryfolders.vdf).</summary>
    public static List<string> GetLibraries(string steamPath)
    {
        var libs = new List<string> { steamPath };
        var vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        try
        {
            if (File.Exists(vdf))
            {
                var root = VdfReader.Parse(File.ReadAllText(vdf));
                var folders = root["libraryfolders"] ?? root;
                foreach (var entry in folders.Children.Values)
                {
                    // Neues Format: "0" { "path" "D:\\SteamLibrary" ... }; altes Format: "1" "D:\\SteamLibrary"
                    var p = entry.Value ?? entry["path"]?.Value;
                    if (string.IsNullOrWhiteSpace(p)) continue;
                    try { libs.Add(Path.GetFullPath(p)); } catch { }
                }
            }
        }
        catch (Exception ex) { Log.Write("libraryfolders.vdf: " + ex.Message); }

        return libs.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists).ToList();
    }

    public static List<SteamInstall> FindInstalls(int appId)
    {
        var result = new List<SteamInstall>();
        if (UiTestMode.Active) return result;
        var steam = GetSteamPath();
        if (steam == null) return result;

        foreach (var lib in GetLibraries(steam))
        {
            var apps = Path.Combine(lib, "steamapps");
            var common = Path.Combine(apps, "common");

            // 1) Offizieller Weg: appmanifest_<id>.acf -> installdir
            try
            {
                var acf = Path.Combine(apps, $"appmanifest_{appId}.acf");
                if (File.Exists(acf))
                {
                    var state = VdfReader.Parse(File.ReadAllText(acf))["AppState"];
                    var dir = state?["installdir"]?.Value;
                    if (!string.IsNullOrWhiteSpace(dir))
                        Add(result, GameValidator.FindClientRoot(Path.Combine(common, dir)), lib);
                }
            }
            catch (Exception ex) { Log.Write("appmanifest: " + ex.Message); }

            // 2) Fallback: Ordnernamen durchsuchen
            try
            {
                if (Directory.Exists(common))
                    foreach (var d in Directory.EnumerateDirectories(common))
                    {
                        var n = Path.GetFileName(d);
                        if (n.Contains("Ring of Elysium", StringComparison.OrdinalIgnoreCase) ||
                            n.Contains("Europa", StringComparison.OrdinalIgnoreCase))
                            Add(result, GameValidator.FindClientRoot(d), lib);
                    }
            }
            catch (Exception ex) { Log.Write("common scan: " + ex.Message); }
        }
        return result;
    }

    /// <summary>
    /// Spielordner laut appmanifest_&lt;id&gt;.acf, auch wenn die Europa_Client.exe fehlt (z. B. vom Virenschutz gelöscht).
    /// </summary>
    public static List<string> ManifestInstallDirs(int appId) =>
        !UiTestMode.Active && GetSteamPath() is { } steam ? ManifestInstallDirs(steam, appId) : new();

    public static List<string> ManifestInstallDirs(string steamPath, int appId)
    {
        var result = new List<string>();
        foreach (var lib in GetLibraries(steamPath))
        {
            try
            {
                var acf = Path.Combine(lib, "steamapps", $"appmanifest_{appId}.acf");
                if (!File.Exists(acf)) continue;
                var dir = VdfReader.Parse(File.ReadAllText(acf))["AppState"]?["installdir"]?.Value;
                if (!string.IsNullOrWhiteSpace(dir)) result.Add(Path.Combine(lib, "steamapps", "common", dir));
            }
            catch (Exception ex) { Log.Write("appmanifest: " + ex.Message); }
        }
        return result;
    }

    private static void Add(List<SteamInstall> list, string? root, string lib)
    {
        if (root == null) return;
        if (list.Any(x => x.Path.Equals(root, StringComparison.OrdinalIgnoreCase))) return;
        list.Add(new SteamInstall { Path = root, Library = lib });
    }
}
