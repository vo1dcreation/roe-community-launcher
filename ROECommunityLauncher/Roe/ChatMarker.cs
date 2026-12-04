using System.Security.Cryptography;
using System.Text;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher.Roe;

/// <summary>
/// Chat im Spiel mit Enter: Der Client von 2022 öffnet seine Chat-Eingabe nur, wenn beim Start eine leere Datei
/// FileDriven\_GM_CONTROL_ im Spielordner liegt (wie in Barrufets join-roe-os, 30.11.2026). Der Launcher legt sie
/// vor dem Start an und entfernt sie nach dem Beenden, aber nur eine, die er selbst angelegt hat. Ein Eintrag in
/// roe-join\chat-marker (dasselbe Format wie das Skript) merkt sich den Ordner, damit nach einem Absturz beim
/// nächsten Start aufgeräumt wird.
/// </summary>
public static class ChatMarker
{
    private const string Folder = "FileDriven", File = "_GM_CONTROL_";
    private static string Records => Path.Combine(RoePaths.Root, "chat-marker");

    private static string Record(string client) =>
        Path.Combine(Records, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(client))).ToLowerInvariant()[..12] + ".txt");

    /// <summary>Eintrag gleichen Namens in beliebiger Schreibweise (wie im Skript).</summary>
    private static string Child(string folder, string name)
    {
        try
        {
            if (Directory.Exists(folder))
                foreach (var e in Directory.EnumerateFileSystemEntries(folder))
                    if (string.Equals(Path.GetFileName(e), name, StringComparison.OrdinalIgnoreCase)) return e;
        }
        catch { }
        return Path.Combine(folder, name);
    }

    private static string Marker(string folder) => Child(Child(folder, Folder), File);

    /// <summary>
    /// Wo die Datei hin muss: in den Ordner der Exe und, bei DirectX 12 (XVersion), zusätzlich in den Hauptordner,
    /// denn die XVersion-Exe liest FileDriven aus dem Hauptordner. Mit der Datei nur in XVersion öffnete Enter nichts.
    /// </summary>
    private static List<string> Targets(string client)
    {
        var list = new List<string> { client };
        var trimmed = client.TrimEnd('\\', '/');
        var parent = Path.GetDirectoryName(trimmed);
        if (string.Equals(Path.GetFileName(trimmed), "XVersion", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(parent) && Directory.Exists(parent))
            list.Add(parent);
        return list;
    }

    /// <summary>Läuft ein Spiel aus diesem Ordner oder aus seinem XVersion-Ordner?</summary>
    private static bool Running(string folder) =>
        VoiceService.GameRunning(folder) || VoiceService.GameRunning(Path.Combine(folder, "XVersion"));

    /// <summary>Legt die Datei an. true, wenn mindestens eine uns gehört (jetzt angelegt oder nach einem Absturz von uns übrig).</summary>
    public static bool Add(string client, Action<string> log)
    {
        bool any = false;
        foreach (var t in Targets(client)) any |= AddOne(t, log);
        return any;
    }

    private static bool AddOne(string folder, Action<string> log)
    {
        var marker = Marker(folder);
        var record = Record(folder);
        if (System.IO.File.Exists(marker)) return System.IO.File.Exists(record);   // war schon da: bleibt, gehört nicht uns
        try
        {
            Directory.CreateDirectory(Records);
            System.IO.File.WriteAllText(record, folder, new UTF8Encoding(false));   // zuerst, damit ein Absturz nichts Unbekanntes hinterlässt
        }
        catch { }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            using (new FileStream(marker, FileMode.CreateNew, FileAccess.Write)) { }
            ActivityLog.Disk($"create {marker} (in-game chat)");
            return true;
        }
        catch (Exception ex)
        {
            try { System.IO.File.Delete(record); } catch { }
            log(Loc.T("chat_marker_fail", marker, ex.Message));
            return false;
        }
    }

    /// <summary>Entfernt unsere Dateien (laut Eintrag). Wartet bis waitSeconds, falls das Spiel noch läuft.</summary>
    public static async Task<bool> RemoveAsync(string client, int waitSeconds, bool ours, Action<string>? log = null)
    {
        bool ok = true;
        foreach (var t in Targets(client)) ok &= await RemoveOneAsync(t, waitSeconds, log);
        return ok;
    }

    private static async Task<bool> RemoveOneAsync(string folder, int waitSeconds, Action<string>? log)
    {
        var record = Record(folder);
        if (!System.IO.File.Exists(record)) return true;   // nicht von uns
        var deadline = DateTime.UtcNow.AddSeconds(waitSeconds);
        while (Running(folder))
        {
            if (DateTime.UtcNow >= deadline) return false;   // läuft noch: beim nächsten Start
            await Task.Delay(1000);
        }
        var marker = Marker(folder);
        try
        {
            if (System.IO.File.Exists(marker)) { System.IO.File.Delete(marker); ActivityLog.Disk($"delete {marker} (in-game chat)"); }
        }
        catch (Exception ex)
        {
            log?.Invoke(Loc.T("chat_marker_remove_fail", marker, ex.Message));
            return false;
        }
        try { System.IO.File.Delete(record); } catch { }
        return true;
    }

    /// <summary>Bei jedem Start: unsere Datei entfernen, wo ein Absturz oder ein geschlossenes Fenster sie liegen ließ.</summary>
    public static async Task RemoveAllAsync()
    {
        try
        {
            if (!Directory.Exists(Records)) return;
            foreach (var f in Directory.EnumerateFiles(Records, "*.txt"))
            {
                string client;
                try { client = System.IO.File.ReadAllText(f).Trim(); } catch { continue; }
                if (client != "" && Directory.Exists(client)) await RemoveOneAsync(client, 0, null);
                else try { System.IO.File.Delete(f); } catch { }
            }
        }
        catch (Exception ex) { Services.Log.Write("chat marker cleanup: " + ex.Message); }
    }
}
