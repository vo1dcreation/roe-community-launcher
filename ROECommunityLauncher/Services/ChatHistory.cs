using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>
/// Chatverlauf auf diesem PC (nur wenn in den Einstellungen erlaubt): je Server und Konto eine Datei in
/// %AppData%\ROECommunityStarter\chat. Flüstern höchstens 1000 Zeilen und 30 Tage, World höchstens 300 Zeilen und 7 Tage.
/// Der Server liefert nach einem Neustart des Launchers nur die neuesten Zeilen; ohne diese Datei wäre der Verlauf weg.
/// </summary>
public static class ChatHistory
{
    public static string Dir => Path.Combine(AppPaths.ConfigDir, "chat");
    private const int MaxLines = 1000, MaxWorld = 300;
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(30), MaxWorldAge = TimeSpan.FromDays(7);
    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = false };

    private sealed class Entry
    {
        public long Id { get; set; }
        public string? Channel { get; set; }   // fehlt in älteren Dateien: dann Flüstern
        public long At { get; set; }
        public string From { get; set; } = "";
        public string To { get; set; } = "";
        public string Text { get; set; } = "";
        public bool Own { get; set; }
        public bool Launcher { get; set; }
    }

    private static string FileFor(string key) =>
        Path.Combine(Dir, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key.ToLowerInvariant())))[..16].ToLowerInvariant() + ".json");

    private static long Oldest => DateTimeOffset.UtcNow.Add(-MaxAge).ToUnixTimeSeconds();
    private static long OldestWorld => DateTimeOffset.UtcNow.Add(-MaxWorldAge).ToUnixTimeSeconds();
    private static bool Fresh(string channel, long at) => at >= (channel == "world" ? OldestWorld : Oldest);

    public static List<SocialClient.ChatLine> Load(string key)
    {
        try
        {
            var f = FileFor(key);
            if (!File.Exists(f)) return new();
            var list = JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(f), Opts) ?? new();
            return list.Select(e => (e, ch: e.Channel == "world" ? "world" : "whisper")).Where(x => Fresh(x.ch, x.e.At)).Select(x => new SocialClient.ChatLine
            {
                Id = x.e.Id, At = x.e.At, Channel = x.ch, From = x.e.From, To = x.e.To, Text = x.e.Text, Own = x.e.Own, Launcher = x.e.Launcher
            }).ToList();
        }
        catch (Exception ex) { Log.Write("chat history load: " + ex.Message); return new(); }
    }

    public static void Save(string key, IEnumerable<SocialClient.ChatLine> lines)
    {
        try
        {
            List<Entry> Pick(string channel, int max)
            {
                var l = lines.Where(x => x.Channel == channel && Fresh(channel, x.At)).OrderBy(x => x.Id)
                    .Select(x => new Entry { Id = x.Id, Channel = channel, At = x.At, From = x.From, To = x.To, Text = x.Text, Own = x.Own, Launcher = x.Launcher })
                    .ToList();
                return l.Count > max ? l.Skip(l.Count - max).ToList() : l;
            }
            var list = Pick("whisper", MaxLines).Concat(Pick("world", MaxWorld)).OrderBy(e => e.Id).ToList();
            Directory.CreateDirectory(Dir);
            var f = FileFor(key);
            var tmp = f + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(list, Opts), new UTF8Encoding(false));
            File.Move(tmp, f, true);
        }
        catch (Exception ex) { Log.Write("chat history save: " + ex.Message); }
    }

    /// <summary>Alle gespeicherten Verläufe löschen (Einstellungen oder Speichern ausgeschaltet).</summary>
    public static void Clear()
    {
        try { if (Directory.Exists(Dir)) Directory.Delete(Dir, true); }
        catch (Exception ex) { Log.Write("chat history clear: " + ex.Message); }
    }
}
