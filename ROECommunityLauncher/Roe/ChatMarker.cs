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

    private static string Marker(string client) => Child(Child(client, Folder), File);

    /// <summary>Legt die Datei an. true, wenn sie uns gehört (jetzt angelegt oder nach einem Absturz von uns übrig).</summary>
    public static bool Add(string client, Action<string> log)
    {
        var marker = Marker(client);
        var record = Record(client);
        if (System.IO.File.Exists(marker)) return System.IO.File.Exists(record);   // war schon da: bleibt, gehört nicht uns
        try
        {
            Directory.CreateDirectory(Records);
            System.IO.File.WriteAllText(record, client, new UTF8Encoding(false));   // zuerst, damit ein Absturz nichts Unbekanntes hinterlässt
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

    /// <summary>Entfernt unsere Datei (ours: Add sagte so, sonst laut Eintrag). Wartet bis waitSeconds, falls das Spiel noch läuft.</summary>
    public static async Task<bool> RemoveAsync(string client, int waitSeconds, bool ours, Action<string>? log = null)
    {
        var record = Record(client);
        if (!ours && !System.IO.File.Exists(record)) return true;
        var deadline = DateTime.UtcNow.AddSeconds(waitSeconds);
        while (VoiceService.GameRunning(client))
        {
            if (DateTime.UtcNow >= deadline) return false;   // läuft noch: beim nächsten Start
            await Task.Delay(1000);
        }
        var marker = Marker(client);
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
                if (client != "" && Directory.Exists(client)) await RemoveAsync(client, 0, false);
                else try { System.IO.File.Delete(f); } catch { }
            }
        }
        catch (Exception ex) { Services.Log.Write("chat marker cleanup: " + ex.Message); }
    }
}
