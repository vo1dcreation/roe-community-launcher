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
}
