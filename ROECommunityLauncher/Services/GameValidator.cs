using System.Security.Cryptography;
using ROECommunityLauncher.Models;

namespace ROECommunityLauncher.Services;

public static class GameValidator
{
    public const string ClientExe = "Europa_Client.exe";
    public const string InstallMarker = "roe-community-install.json";

    /// <summary>Findet den Ordner, in dem Europa_Client.exe liegt (gewaehlter Ordner oder direkte Unterordner).</summary>
    public static string? FindClientRoot(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return null;
        try
        {
            if (File.Exists(Path.Combine(folder, ClientExe))) return Path.GetFullPath(folder);
            foreach (var sub in Directory.EnumerateDirectories(folder))
                if (File.Exists(Path.Combine(sub, ClientExe))) return Path.GetFullPath(sub);
        }
        catch (Exception ex) { Log.Write("FindClientRoot: " + ex.Message); }
        return null;
    }

    public static string QuickCheck(string root)
    {
        var info = new FileInfo(Path.Combine(root, ClientExe));
        return $"{ClientExe} · {info.Length / 1024 / 1024} MB · {info.LastWriteTime:g}";
    }

    public static bool HasCommunityMarker(string root) => File.Exists(Path.Combine(root, InstallMarker));

    /// <summary>Vollstaendige Pruefung gegen ein (signiertes) Manifest. Liefert die Liste der Probleme.</summary>
    public static async Task<List<string>> VerifyAsync(string root, ReleaseManifest manifest, IProgress<(int Done, int Total)>? progress, CancellationToken ct)
    {
        var problems = new List<string>();
        int i = 0;
        foreach (var f in manifest.Files)
        {
            ct.ThrowIfCancellationRequested();
            var full = DownloadService.SafeCombine(root, f.Path);
            if (!File.Exists(full)) problems.Add($"Fehlt: {f.Path}");
            else if (new FileInfo(full).Length != f.Size) problems.Add($"Falsche Groesse: {f.Path}");
            else
            {
                await using var fs = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
                var hash = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct));
                if (!hash.Equals(f.Sha256, StringComparison.OrdinalIgnoreCase)) problems.Add($"Beschaedigt: {f.Path}");
            }
            progress?.Report((++i, manifest.Files.Count));
        }
        return problems;
    }
}
