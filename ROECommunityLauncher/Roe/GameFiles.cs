using System.Text.Json;
using System.Text.Json.Nodes;

using ROECommunityLauncher.Services;

namespace ROECommunityLauncher.Roe;

/// <summary>Spielstand-Prüfungen: getestete Spielversion und Änderungen durch andere Launcher.</summary>
public static class GameFiles
{
    // Getestete Europa_Client.exe-Builds 2022-0.2.989.0 x64: Hauptordner (DX11) und XVersion (DX12).
    private static readonly string[] ExpectedExe =
    {
        "2dca9b1e122e21363e14eeeb2372598c773205a907ed8d2b2d54a7229ad6ba18",
        "e076dddcab4b48d52b920a84bbee125c8b452900ae90cea2f190f2e3654ff81d"
    };

    private sealed record Orig(string Path, long Size, string Sha);
    private static readonly Orig[] Originals =
    {
        new(@"SFC\Common.sfc", 24781543, "8c220227044411b0282ca08196f68f78183bfe692b1ffdfa6bb9ed41868d0e35"),
        new(@"SFC\TableBin.sfc", 29917290, "d665fec68ce52352fcd9f232d3447fafec35a079beb91f514e612733ca1cd288"),
        new(@"SFC\UI.sfc", 145656512, "c6ea81c7bce90f9fd370b3f1fe6dce303279ce3b263573ad9b29c874675b07a2"),
        new(@"data_dyn.sfc", 2432544, "644861de1b3be6b16af2549ceae66a20f258dea057299c989cff4f3c9fae4cf9"),
        new(@"data_org_dyn.sfc", 2432544, "644861de1b3be6b16af2549ceae66a20f258dea057299c989cff4f3c9fae4cf9"),
        new(@"Cache\otherbin.sfc", 82786448, "fdf4844a879acc383242b4264661e6c7700ff2e564b0a2cd57fa5aa9f07b91e3"),
        new(@"Cache\Data\world\ActorCreationScreen\ActorCreationScreen.sfc", 1210287, "c60273c83ae486fc854bd6848a263c65c2871c2b6d7e5452269e4c059d99626d")
    };
    private static readonly string[] OriginalVoiceSha =
    {
        "1444509a07c560b4f72539cc80b5fe980770566bb7d35f203db9251e850c27ef",
        "bc174a98d8899728ec51de63553c7c4a368ccd2d6729f012a2349e69335d9bd4"
    };
    private static readonly string[] AddedFiles =
    {
        "data_exp.vfs", "dinput8.dll", "dinput.dll", "version.dll", "winmm.dll", "winhttp.dll", "wininet.dll",
        "dxgi.dll", "d3d9.dll", "d3d10.dll", "d3d11.dll", "d3d12.dll", "ddraw.dll", "dsound.dll", "xinput1_3.dll", "xinput1_4.dll",
        "xinput9_1_0.dll", "opengl32.dll", "iphlpapi.dll", "ws2_32.dll", "wsock32.dll", "hid.dll", "msimg32.dll"
    };

    /// <summary>Spielordner prüfen: Europa_Client.exe vorhanden und getestete Version. Wirft sonst.</summary>
    public static string ValidateClient(string folder)
    {
        if (!RoePaths.IsClient(folder)) throw new InvalidOperationException(Loc.T("gf_noexe", folder));
        var full = Path.GetFullPath(folder);
        var sha = Hashing.Sha256File(Path.Combine(full, RoePaths.ClientExe));
        if (!ExpectedExe.Contains(sha, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException(Loc.T("gf_wrongver"));
        return full;
    }

    /// <summary>Hauptordner des Spiels und ob XVersion (DX12) gemeint ist.</summary>
    public static (string Base, bool Dx12) SplitFolder(string folder)
    {
        var t = (folder ?? "").TrimEnd('\\', '/');
        if (t != "" && Path.GetFileName(t) == "XVersion" && Path.GetDirectoryName(t) is { Length: > 0 } parent) return (parent, true);
        return (t, false);
    }

    public static string? ChooseFolder(string baseFolder, bool dx12, out string problem)
    {
        problem = "";
        if (string.IsNullOrEmpty(baseFolder)) { problem = Loc.T("gf_choose_none"); return null; }
        var folder = dx12 ? Path.Combine(baseFolder, "XVersion") : baseFolder;
        if (RoePaths.IsClient(folder)) return folder;
        if (dx12) problem = Loc.T("gf_no_dx12");
        else if (RoePaths.IsClient(Path.Combine(baseFolder, "XVersion"))) problem = Loc.T("gf_no_dx11");
        else problem = Loc.T("gf_no_exe");
        return null;
    }

    // ----- Änderungen durch andere Launcher -----
    private sealed class CacheEntry { public long size { get; set; } public long time { get; set; } public string sha256 { get; set; } = ""; }

    private static Dictionary<string, CacheEntry> ReadCache()
    {
        try
        {
            var root = JsonNode.Parse(File.ReadAllText(RoePaths.FileCheckCache));
            return root?["files"]?.Deserialize<Dictionary<string, CacheEntry>>() ?? new();
        }
        catch { return new(); }
    }

    private static string CachedSha(FileInfo info, Dictionary<string, CacheEntry> cache, ref bool changed)
    {
        var key = info.FullName.ToLowerInvariant();
        var time = info.LastWriteTimeUtc.Ticks;
        if (cache.TryGetValue(key, out var e) && e.size == info.Length && e.time == time && e.sha256 != "") return e.sha256;
        var sha = Hashing.Sha256File(info.FullName);
        cache[key] = new CacheEntry { size = info.Length, time = time, sha256 = sha };
        changed = true;
        return sha;
    }

    public static string GameBase(string client)
    {
        var t = client.TrimEnd('\\', '/');
        return Path.GetFileName(t) == "XVersion" && Path.GetDirectoryName(t) is { Length: > 0 } p ? p : t;
    }

    /// <summary>
    /// "In Steam reparieren" nur anbieten, wenn etwas fehlt oder geändert ist (zusätzliche Dateien entfernt Steam nicht)
    /// und der Spielordner eine Steam-Installation ist (steam://validate prüft nur diese).
    /// </summary>
    public static bool CanRepairInSteam(IEnumerable<string> found, string client, IEnumerable<string> steamFolders)
    {
        if (!found.Any(f => !f.EndsWith("|added"))) return false;
        return IsSteamInstall(client, steamFolders);
    }

    /// <summary>Liegt der Spielordner in einer der Steam-Installationen?</summary>
    public static bool IsSteamInstall(string client, IEnumerable<string> steamFolders)
    {
        static string Normalize(string folder) => GameBase(Path.GetFullPath(folder));
        var game = Normalize(client);
        return steamFolders.Any(s => string.Equals(Normalize(s), game, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Abweichungen vom Original ("X geändert/fehlt/hinzugefügt"). Leer = alles original.</summary>
    public static List<string> ChangedFiles(string client)
    {
        var baseDir = GameBase(client);
        var own = baseDir != client.TrimEnd('\\', '/') ? @"XVersion\" : "";
        var cache = ReadCache(); bool changed = false;
        var found = new List<string>();
        foreach (var f in Originals)
        {
            var info = new FileInfo(Path.Combine(baseDir, f.Path));
            if (!info.Exists) found.Add($"{f.Path}|missing");
            else if (info.Length != f.Size || !Hashing.Same(CachedSha(info, cache, ref changed), f.Sha)) found.Add($"{f.Path}|changed");
        }
        var vi = new FileInfo(Path.Combine(client, VoiceService.VoiceFile));
        if (!vi.Exists) found.Add($"{own}{VoiceService.VoiceFile}|missing");
        else
        {
            var sha = CachedSha(vi, cache, ref changed);
            var record = VoiceService.ReadRecord(Path.Combine(RoePaths.VoiceBackups, RoePaths.GroupId(client)));
            if (!OriginalVoiceSha.Contains(sha, StringComparer.OrdinalIgnoreCase) && !(record != null && Hashing.Same(sha, record.installed)))
                found.Add($"{own}{VoiceService.VoiceFile}|changed");
        }
        foreach (var folder in new[] { client.TrimEnd('\\', '/'), baseDir }.Distinct())
        {
            var prefix = folder != baseDir ? @"XVersion\" : "";
            foreach (var name in AddedFiles) if (File.Exists(Path.Combine(folder, name))) found.Add($"{prefix}{name}|added");
        }
        if (changed)
            try
            {
                Directory.CreateDirectory(RoePaths.Root);
                File.WriteAllText(RoePaths.FileCheckCache, new JsonObject { ["files"] = JsonSerializer.SerializeToNode(cache) }.ToJsonString());
            }
            catch { }
        return found;
    }

    /// <summary>Einträge "pfad|missing|changed|added" als Hinweistext.</summary>
    public static string Describe(List<string> found, string client)
    {
        string Item(string f)
        {
            var parts = f.Split('|');
            var kind = parts.Length > 1 ? parts[1] switch { "missing" => Loc.T("gf_kind_missing"), "added" => Loc.T("gf_kind_added"), _ => Loc.T("gf_kind_changed") } : "";
            return $"{parts[0]} ({kind})";
        }
        var names = string.Join(", ", found.Take(4).Select(Item)) + (found.Count > 4 ? Loc.T("gf_more", found.Count - 4) : "");
        var lines = new List<string> { Loc.T("gf_changed", names) };
        if (found.Any(f => !f.EndsWith("|added"))) lines.Add(Loc.T("gf_verify", VoiceService.VerifyHint));
        var added = found.Where(f => f.EndsWith("|added")).Select(f => f.Split('|')[0]).ToList();
        if (added.Count > 0) lines.Add(Loc.T("gf_added", string.Join(", ", added), GameBase(client)));
        return string.Join("\n", lines);
    }
}
