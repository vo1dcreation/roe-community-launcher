using System.Diagnostics;
using System.Text;
using System.Text.Json;

using ROECommunityLauncher.Services;

namespace ROECommunityLauncher.Roe;

public sealed class VoiceRecord
{
    public string folder { get; set; } = "";
    public string original { get; set; } = "";
    public string installed { get; set; } = "";
}

/// <summary>Sprachchat: Die mitgelieferte GCloudVoice.dll ersetzt während des Spiels die des Spiels; das Original kommt danach zurück.</summary>
public static class VoiceService
{
    public const string VoiceFile = "GCloudVoice.dll";
    public const string BackupName = "roe-join-backup";
    public static string VerifyHint => Loc.T("verify_hint");

    /// <summary>SHA-256 der veröffentlichten GCloudVoice.dll (siehe THIRD_PARTY.md).</summary>
    public const string PublishedSha256 = "a5f1112a8f282c390348bbca7ce2d8056d017d6397a5919343deb55d39474b82";

    public static string BundledDll => Path.Combine(AppContext.BaseDirectory, "tools", "voice", VoiceFile);

    private static string BackupFolder(string client) => Path.Combine(RoePaths.VoiceBackups, RoePaths.GroupId(client));
    private static string OriginalPath(string client) => Path.Combine(client, BackupName, VoiceFile);

    public static VoiceRecord? ReadRecord(string folder)
    {
        try { return JsonSerializer.Deserialize<VoiceRecord>(File.ReadAllText(Path.Combine(folder, "backup.json"))); }
        catch { return null; }
    }

    private static void WriteRecord(string folder, VoiceRecord r)
    {
        Directory.CreateDirectory(folder);
        var tmp = Path.Combine(folder, "backup.json.tmp");
        File.WriteAllText(tmp, JsonSerializer.Serialize(r, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        File.Move(tmp, Path.Combine(folder, "backup.json"), true);
    }

    internal static bool GameRunning(string client)
    {
        var exe = Path.Combine(client, RoePaths.ClientExe);
        var running = false;
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(RoePaths.ClientExe)))
            using (p)
                try { running |= string.Equals(p.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase); } catch { }
        return running;
    }

    /// <summary>Kopiert über eine Temp-Datei; "" wenn das Ziel danach den Hash hat, sonst der Fehler.</summary>
    private static string CopyChecked(string source, string target, string hash)
    {
        var temp = target + ".roe-join";
        ActivityLog.Disk($"copy {source} → {target}");
        try
        {
            File.Copy(source, temp, true);
            if (!Hashing.Same(Hashing.Sha256File(temp), hash)) throw new IOException("copy mismatch");
            if (File.Exists(target)) File.Replace(temp, target, null); else File.Move(temp, target);
            return "";
        }
        catch (Exception ex) { try { File.Delete(temp); } catch { } return ex.Message; }
    }

    public static bool IsDll64(byte[] b)
    {
        if (b.Length < 64 || b[0] != 0x4D || b[1] != 0x5A) return false;
        int pe = BitConverter.ToInt32(b, 0x3c);
        if (pe < 0 || pe + 24 > b.Length) return false;
        return BitConverter.ToUInt32(b, pe) == 0x4550 && BitConverter.ToUInt16(b, pe + 4) == 0x8664 && (BitConverter.ToUInt16(b, pe + 22) & 0x2000) != 0;
    }

    /// <summary>Warum die Datei nicht unsere Voice-DLL sein kann; "" wenn sie es sein kann.</summary>
    public static string DllProblem(string dll, string? client)
    {
        if (!File.Exists(dll)) return Loc.T("v_reason_missing");
        if (RoePaths.IsClient(Path.GetDirectoryName(dll))) return Loc.T("v_reason_invalid");
        byte[] bytes;
        try { bytes = File.ReadAllBytes(dll); } catch { return Loc.T("v_reason_invalid"); }
        if (!IsDll64(bytes)) return Loc.T("v_reason_invalid");
        if (!Encoding.ASCII.GetString(bytes).Contains("GetVoiceEngine")) return Loc.T("v_reason_invalid");
        if (string.IsNullOrEmpty(client)) return "";
        var hash = Hashing.Sha256File(dll);
        var record = ReadRecord(BackupFolder(client));
        var original = Loc.T("v_reason_invalid");
        if (record != null && Hashing.Same(hash, record.original)) return original;
        string? current = null;
        try { current = Hashing.Sha256File(Path.Combine(client, VoiceFile)); } catch { }
        if (Hashing.Same(hash, current) && !(record != null && Hashing.Same(hash, record.installed))) return original;
        return "";
    }

    /// <summary>Legt das Original zurück. false, wenn es nicht ging.</summary>
    public static async Task<bool> RestoreAsync(string client, int waitSeconds, Action<string> log)
    {
        var folder = BackupFolder(client);
        var record = ReadRecord(folder);
        if (record == null) return true;
        var target = Path.Combine(client, VoiceFile);
        string? current;
        if (!File.Exists(target)) current = record.installed;
        else
        {
            try { current = Hashing.Sha256File(target); }
            catch { log(Loc.T("v_restore_fail", Loc.T("v_reason_copy"), VerifyHint)); return false; }
        }
        if (!Hashing.Same(current, record.installed)) return true; // Original ist schon zurück, oder Steam hat die Datei ersetzt

        var deadline = DateTime.UtcNow.AddSeconds(waitSeconds);
        while (GameRunning(client))
        {
            if (DateTime.UtcNow >= deadline) { log(Loc.T("v_restore_later")); return false; }
            await Task.Delay(1000);
        }
        var saved = OriginalPath(client);
        bool good = false;
        try { good = Hashing.Same(Hashing.Sha256File(saved), record.original); } catch { }
        if (!good) { log(Loc.T("v_restore_fail", Loc.T("v_reason_nobackup"), VerifyHint)); return false; }

        string problem = "";
        for (int i = 0; i < 5; i++)
        {
            problem = CopyChecked(saved, target, record.original);
            if (problem == "") { log(Loc.T("v_restored")); return true; }
            await Task.Delay(1000);
        }
        log(Loc.T("v_restore_fail", Loc.T("v_reason_copy"), VerifyHint));
        return false;
    }

    /// <summary>Bei jedem Start: Das Original zurück, wo unsere DLL nach einem Absturz liegen blieb.</summary>
    public static async Task RestoreAllAsync(Action<string> log)
    {
        try
        {
            if (!Directory.Exists(RoePaths.VoiceBackups)) return;
            foreach (var f in Directory.EnumerateFiles(RoePaths.VoiceBackups, "backup.json", SearchOption.AllDirectories))
            {
                var r = ReadRecord(Path.GetDirectoryName(f)!);
                if (r != null && r.folder != "" && Directory.Exists(r.folder)) await RestoreAsync(r.folder, 0, log);
            }
        }
        catch (Exception ex) { Services.Log.Write("RestoreAll: " + ex.Message); }
    }

    /// <summary>Sichert die DLL des Spiels und legt unsere hinein. true, wenn unsere an Ort und Stelle ist.</summary>
    public static bool Install(string client, string ours, Action<string> log)
    {
        string expected;
        try { expected = Hashing.Sha256File(ours); }
        catch { log(Loc.T("v_off", Loc.T("v_reason_missing"))); return false; }
        var problem = DllProblem(ours, client);
        if (problem != "") { log(Loc.T("v_off", problem)); return false; }
        var target = Path.Combine(client, VoiceFile);
        if (GameRunning(client)) { log(Loc.T("v_running")); return false; }
        var folder = BackupFolder(client);

        if (!File.Exists(target))
        {
            var record = ReadRecord(folder);
            bool good = false;
            try { good = record != null && Hashing.Same(Hashing.Sha256File(OriginalPath(client)), record.original); } catch { }
            if (good && record != null && !Hashing.Same(record.installed, expected))
            {
                try { WriteRecord(folder, new VoiceRecord { folder = client, original = record.original, installed = expected }); } catch { good = false; }
            }
            var p = CopyChecked(ours, target, expected);
            if (p != "") { log(Loc.T("v_off", Loc.T("v_reason_copy"))); return false; }
            log(good ? Loc.T("v_on") : Loc.T("v_on_nobackup", VerifyHint));
            return true;
        }

        string cur;
        try { cur = Hashing.Sha256File(target); }
        catch (Exception ex)
        {
            // Gesperrte DLL darf den Beitritt nicht abbrechen
            Services.Log.Write("voice: " + ex.Message);
            log(Loc.T("v_off", Loc.T("v_reason_copy")));
            return false;
        }
        if (Hashing.Same(cur, expected))
        {
            var record = ReadRecord(folder);
            bool good = false;
            try { good = record != null && Hashing.Same(record.installed, expected) && Hashing.Same(Hashing.Sha256File(OriginalPath(client)), record.original); } catch { }
            log(good ? Loc.T("v_on") : Loc.T("v_on_nobackup", VerifyHint));
            return true;
        }

        // Liegt noch unsere frühere DLL im Spiel (Wiederherstellen scheiterte), darf sie die Sicherung des Originals nicht ersetzen
        var previous = ReadRecord(folder);
        if (previous != null && Hashing.Same(cur, previous.installed))
        {
            bool good = false;
            try { good = Hashing.Same(Hashing.Sha256File(OriginalPath(client)), previous.original); } catch { }
            if (CopyChecked(ours, target, expected) != "") { log(Loc.T("v_off", Loc.T("v_reason_copy"))); return false; }
            try { WriteRecord(folder, new VoiceRecord { folder = client, original = previous.original, installed = expected }); }
            catch (Exception ex)
            {
                // Ohne Eintrag erkennt das Zurückspielen unsere DLL später nicht: gleich das Original zurück
                Services.Log.Write("voice: " + ex.Message);
                if (good && CopyChecked(OriginalPath(client), target, previous.original) == "") { log(Loc.T("v_off", Loc.T("v_reason_backup"))); return false; }
                log(Loc.T("v_on_nobackup", VerifyHint));   // unsere DLL bleibt im Spiel
                return true;
            }
            log(good ? Loc.T("v_on") : Loc.T("v_on_nobackup", VerifyHint));
            return true;
        }

        string err = "";
        var original = OriginalPath(client);
        try { Directory.CreateDirectory(folder); Directory.CreateDirectory(Path.GetDirectoryName(original)!); } catch (Exception ex) { err = ex.Message; }
        if (err == "") err = CopyChecked(target, original, cur);
        if (err == "")
        {
            try
            {
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(original)!, "README.txt"),
                    $"Original {VoiceFile} of the game, backed up by RoE Community Launcher before the voice chat DLL was installed.\r\nThe launcher restores it automatically after the game. Manual restore: copy this file into {client} and replace the existing file.\r\n", Encoding.ASCII);
            }
            catch { }
            try { WriteRecord(folder, new VoiceRecord { folder = client, original = cur, installed = expected }); } catch (Exception ex) { err = ex.Message; }
        }
        if (err != "") { log(Loc.T("v_off", Loc.T("v_reason_backup"))); return false; }
        err = CopyChecked(ours, target, expected);
        if (err != "") { log(Loc.T("v_off", Loc.T("v_reason_copy"))); return false; }
        log(Loc.T("v_on"));
        return true;
    }
}
