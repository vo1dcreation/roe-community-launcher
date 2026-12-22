using System.Globalization;
using System.IO;
using System.Text.Json;
using ROECommunityLauncher.Models;
using ROECommunityLauncher.Services;

namespace ROECommunityLauncher.Games;

/// <summary>Solitär-Daten auf diesem PC: Statistik, Tages-Challenge und angefangene Spiele. Bleibt lokal.</summary>
public sealed class SolitaireData
{
    public int Played { get; set; }
    public int Won { get; set; }
    public long BestMs { get; set; }
    public int Streak { get; set; }
    public string LastDailyWin { get; set; } = "";
    public string Mode { get; set; } = "daily";
    /// <summary>Tag (yyyyMMdd) → geprüfte, lösbare Mischung.</summary>
    public string DailyDate { get; set; } = "";
    public int DailySeed { get; set; }
    public long DailyBestMs { get; set; }
    public string SavedDaily { get; set; } = "";
    public string SavedDailyDate { get; set; } = "";
    public string SavedFree { get; set; } = "";
    /// <summary>Gelöste Tages-Challenge, die noch nicht eingereicht werden konnte: Tag|Seed|ms|Punkte|Züge.</summary>
    public string Pending { get; set; } = "";
    /// <summary>Konto und Server zu <see cref="Pending"/> (leer bei älteren Einträgen).</summary>
    public string PendingName { get; set; } = "";
    public string PendingServer { get; set; } = "";
    /// <summary>Laufende Herausforderung im freien Spiel: von/an wen und mit welchem Seed.</summary>
    public string ChallengeWith { get; set; } = "";
    public int ChallengeSeed { get; set; }

    // Minesweeper
    public string MsLevel { get; set; } = "easy";
    public int MsPlayed { get; set; }
    public int MsWon { get; set; }
    /// <summary>Bestzeit je Schwierigkeit (easy, medium, hard) in ms.</summary>
    public Dictionary<string, long> MsBest { get; set; } = new();
}

public static class SolitaireStore
{
    private static string File => Path.Combine(AppPaths.ConfigDir, "solitaire.json");

    public static SolitaireData Load()
    {
        try { if (System.IO.File.Exists(File)) return JsonSerializer.Deserialize<SolitaireData>(System.IO.File.ReadAllText(File), Json.Options) ?? new(); }
        catch (Exception ex) { Log.Write("solitaire: " + ex.Message); }
        return new();
    }

    public static void Save(SolitaireData d)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.ConfigDir);
            var tmp = File + ".tmp";
            System.IO.File.WriteAllText(tmp, JsonSerializer.Serialize(d, Json.Options));
            System.IO.File.Move(tmp, File, true);
        }
        catch (Exception ex) { Log.Write("solitaire: " + ex.Message); }
    }

    public static string Today => DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
}
