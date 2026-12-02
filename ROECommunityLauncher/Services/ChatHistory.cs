using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ROECommunityLauncher.Roe;

namespace ROECommunityLauncher.Services;

/// <summary>
/// Flüsterverlauf auf diesem PC (nur wenn in den Einstellungen erlaubt): je Server und Konto eine Datei in
/// %AppData%\ROECommunityStarter\chat, höchstens 1000 Zeilen und 30 Tage. World-Zeilen werden nicht gespeichert.
/// Der Server hebt Flüsternachrichten nur kurz auf; ohne diese Datei wäre ein Gespräch nach dem Neustart weg.
/// </summary>
public static class ChatHistory
{
    public static string Dir => Path.Combine(AppPaths.ConfigDir, "chat");
    private const int MaxLines = 1000;
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);
    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = false };

    private sealed class Entry
    {
        public long Id { get; set; }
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

    public static List<SocialClient.ChatLine> Load(string key)
    {
        try
        {
            var f = FileFor(key);
            if (!File.Exists(f)) return new();
            var list = JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(f), Opts) ?? new();
            return list.Where(e => e.At >= Oldest).Select(e => new SocialClient.ChatLine
            {
                Id = e.Id, At = e.At, Channel = "whisper", From = e.From, To = e.To, Text = e.Text, Own = e.Own, Launcher = e.Launcher
            }).ToList();
        }
        catch (Exception ex) { Log.Write("chat history load: " + ex.Message); return new(); }
    }

    public static void Save(string key, IEnumerable<SocialClient.ChatLine> lines)
    {
        try
        {
            var list = lines.Where(l => l.Channel == "whisper" && l.At >= Oldest).OrderBy(l => l.Id)
                .Select(l => new Entry { Id = l.Id, At = l.At, From = l.From, To = l.To, Text = l.Text, Own = l.Own, Launcher = l.Launcher })
                .ToList();
            if (list.Count > MaxLines) list = list.Skip(list.Count - MaxLines).ToList();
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
