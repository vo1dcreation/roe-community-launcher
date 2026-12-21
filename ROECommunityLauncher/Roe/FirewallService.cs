using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using ROECommunityLauncher.Services;
using System.Text.RegularExpressions;

namespace ROECommunityLauncher.Roe;

public sealed class FwRule
{
    public string Name { get; set; } = "";
    public string Group { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Description { get; set; } = "";
    public string Program { get; set; } = "";
    public string Direction { get; set; } = "";
    public bool Enabled { get; set; }
    public bool Local { get; set; }
}

public sealed class FwQuery
{
    public List<FwRule> Roe = new();      // alle ROE2022-*-Regeln
    public List<FwRule> Foreign = new();  // fremde, aktive Blockregeln für Spielprogramme
    public List<FwRule> Active = new();   // Regeln dieses Ordners, wie Windows sie anwendet
    public List<string> Problems = new();
    public List<string> Others = new();
}

public sealed class FwFolder
{
    public string Group = "";
    public List<FwRule> Own = new(), Other = new(), Fixed = new();
}

public sealed class StepResult
{
    public bool Ok; public string Reason = ""; public string Detail = "";
    public string Note => Reason switch
    {
        "done" or "" => "",
        "declined" or "not-admin" or "no-start" => Loc.T("fw_note_declined"),
        _ => Loc.T("fw_note_failed")
    };
}

public sealed class FwCheck { public List<string> Problems = new(); public List<FwRule> Blocking = new(); }
public sealed class FwPlan { public string[]? Wanted; public bool RulesOn; public StepResult? Step; public bool NeedsCheck; }

public static class FirewallService
{
    /// <summary>Fenster des Launchers: Die Windows-Administratorabfrage gehört dazu und erscheint so im Vordergrund statt nur blinkend in der Taskleiste.</summary>
    public static IntPtr OwnerWindow { get; set; }

    // ---------- Programme eines Spielordners ----------
    public static List<string> GamePrograms(string client)
    {
        var nested = Directory.EnumerateFiles(client, "Europa_Client.exe", SearchOption.AllDirectories)
            .Select(Path.GetDirectoryName).Where(d => d != null && !string.Equals(d, client.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            .Select(d => d!.TrimEnd('\\') + "\\").ToList();
        return Directory.EnumerateFiles(client, "*.exe", SearchOption.AllDirectories)
            .Where(p => !nested.Any(n => p.StartsWith(n, StringComparison.OrdinalIgnoreCase))).ToList();
    }

    public static List<Process> RunningGame(IEnumerable<string> programs)
    {
        var found = new List<Process>();
        var set = programs.ToList();
        foreach (var name in set.Select(p => Path.GetFileNameWithoutExtension(p)).Distinct(StringComparer.OrdinalIgnoreCase))
            foreach (var p in Process.GetProcessesByName(name))
            {
                var match = false;
                try { match = set.Any(x => string.Equals(x, p.MainModule?.FileName, StringComparison.OrdinalIgnoreCase)); } catch { }
                if (match) found.Add(p); else p.Dispose();
            }
        return found;
    }

    public static void AssertGameClosed(IEnumerable<string> programs)
    {
        var running = RunningGame(programs);
        running.ForEach(p => p.Dispose());
        if (running.Count > 0)
            throw new InvalidOperationException(Loc.T("fw_game_running"));
    }

    public static bool IsAdministrator()
    {
        try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } catch { return false; }
    }

    // ---------- Abfrage per PowerShell ----------
    /// <summary>
    /// Text als PowerShell-Literal in einfachen Anführungszeichen. PowerShell behandelt neben ' auch die typografischen
    /// Zeichen ‘ ’ ‚ ‛ als einfaches Anführungszeichen; jedes davon wird deshalb verdoppelt.
    /// </summary>
    private static string PsQuote(string s) => "'" + Regex.Replace(s, "['\u2018\u2019\u201A\u201B]", m => m.Value + m.Value) + "'";

    private static async Task<(int Code, string Out)> RunPowerShellAsync(string script, int timeoutMs = 60000)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        psi.ArgumentList.Add("-NoProfile"); psi.ArgumentList.Add("-NonInteractive");
        psi.ArgumentList.Add("-ExecutionPolicy"); psi.ArgumentList.Add("Bypass");
        psi.ArgumentList.Add("-EncodedCommand");
        psi.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes("[Console]::OutputEncoding=[Text.Encoding]::UTF8\n" + script)));
        ActivityLog.Sys("PowerShell: read firewall rules (read-only)");
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("PowerShell could not be started.");
        var output = p.StandardOutput.ReadToEndAsync();
        _ = p.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(timeoutMs);
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException) { try { p.Kill(true); } catch { } throw new TimeoutException(Loc.T("fw_timeout")); }
        return (p.ExitCode, await output);
    }

    private static List<JsonElement> Arr(JsonElement e, string prop)
    {
        var list = new List<JsonElement>();
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(prop, out var v)) return list;
        if (v.ValueKind == JsonValueKind.Array) list.AddRange(v.EnumerateArray());
        else if (v.ValueKind is JsonValueKind.Object or JsonValueKind.String) list.Add(v);
        return list;
    }
    private static string S(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : "";

    public static async Task<FwQuery> QueryAsync(IEnumerable<string> programs, string group)
    {
        var progs = "@(" + string.Join(",", programs.Select(PsQuote)) + ")";
        var script = $@"
$ErrorActionPreference='SilentlyContinue'
$group={PsQuote(group)}
$programs={progs}
if(-not (Get-Command Get-NetFirewallRule)){{ exit 1 }}
$qe=@()
$roe=@(Get-NetFirewallRule -Group 'ROE2022-*' -ErrorVariable +qe | ForEach-Object {{ [pscustomobject]@{{ Name=$_.Name; Group=$_.Group; DisplayName=""$($_.DisplayName)""; Description=""$($_.Description)""; Enabled=""$($_.Enabled)""; Direction=""$($_.Direction)""; Program=""$((($_ | Get-NetFirewallApplicationFilter).Program))"" }} }})
$foreign=@()
$filters=@(Get-NetFirewallApplicationFilter -PolicyStore ActiveStore -ErrorVariable +qe | Where-Object {{ $p=[Environment]::ExpandEnvironmentVariables(""$($_.Program)""); $programs | Where-Object {{ $_ -ieq $p }} }})
foreach($f in $filters){{ foreach($r in @($f | Get-NetFirewallRule)){{
  if(""$($r.Action)"" -ne 'Block' -or ""$($r.Enabled)"" -ne 'True' -or ""$($r.Group)"" -like 'ROE2022-*'){{ continue }}
  $foreign += [pscustomobject]@{{ Name=$r.Name; DisplayName=""$($r.DisplayName)""; Program=[Environment]::ExpandEnvironmentVariables(""$($f.Program)""); Direction=""$($r.Direction)""; Local=(""$($r.PolicyStoreSourceType)"" -eq 'Local') }} }} }}
$active=@(Get-NetFirewallRule -Group $group -PolicyStore ActiveStore -ErrorVariable +qe | ForEach-Object {{ [pscustomobject]@{{ Name=$_.Name; Enabled=""$($_.Enabled)""; Description=""$($_.Description)""; Program=[Environment]::ExpandEnvironmentVariables(""$((($_ | Get-NetFirewallApplicationFilter).Program))"") }} }})
$svc=Get-Service -Name mpssvc
if($svc -and $svc.Status -eq 'Running' -and @($qe | Where-Object {{ $_.CategoryInfo.Category -ne 'ObjectNotFound' }}).Count -gt 0){{ exit 1 }}
$problems=@()
if(-not $svc -or $svc.Status -ne 'Running'){{ $problems += 'svc' }}
foreach($pr in @(Get-NetFirewallProfile -PolicyStore ActiveStore)){{
  if(""$($pr.Enabled)"" -eq 'False'){{ $problems += ""off:$($pr.Name)"" }}
  if(""$($pr.AllowLocalFirewallRules)"" -eq 'False'){{ $problems += ""nolocal:$($pr.Name)"" }} }}
$others=@(Get-CimInstance -Namespace root/SecurityCenter2 -ClassName FirewallProduct | ForEach-Object {{ ""$($_.displayName)"" }} | Where-Object {{ $_ -and $_ -notmatch 'Windows' }} | Sort-Object -Unique)
[pscustomobject]@{{ roe=$roe; foreign=$foreign; active=$active; problems=$problems; others=$others }} | ConvertTo-Json -Depth 5 -Compress
";
        var (code, output) = await RunPowerShellAsync(script);
        var q = new FwQuery();
        var start = output.IndexOf('{');
        // Fehlgeschlagene Abfrage ist nicht „keine Regeln“
        if (code != 0 || start < 0)
        {
            Services.Log.Write($"firewall: query failed (exit {code})");
            throw new InvalidDataException(Loc.T("fw_query_failed"));
        }
        using var doc = JsonDocument.Parse(output[start..]);
        var root = doc.RootElement;
        FwRule R(JsonElement e) => new()
        {
            Name = S(e, "Name"), Group = S(e, "Group"), DisplayName = S(e, "DisplayName"), Description = S(e, "Description"),
            Program = S(e, "Program"), Direction = S(e, "Direction"), Enabled = S(e, "Enabled") == "True",
            Local = e.ValueKind == JsonValueKind.Object && e.TryGetProperty("Local", out var l) && l.ValueKind == JsonValueKind.True
        };
        q.Roe = Arr(root, "roe").Select(R).ToList();
        q.Foreign = Arr(root, "foreign").Select(R).ToList();
        q.Active = Arr(root, "active").Select(R).ToList();
        q.Problems = Arr(root, "problems").Select(x => x.ToString()).ToList();
        q.Others = Arr(root, "others").Select(x => x.ToString()).ToList();
        return q;
    }

    public static FwFolder FolderRules(string client, List<string> programs, FwQuery q)
    {
        var id = RoePaths.GroupId(client);
        var group = $"ROE2022-join-{id}";
        var f = new FwFolder { Group = group };
        f.Own = q.Roe.Where(r => r.Group == group).ToList();
        f.Other = q.Roe.Where(r => r.Group != group && (r.Group == $"ROE2022-local-{id}" ||
                  programs.Contains(r.Program, StringComparer.OrdinalIgnoreCase))).ToList();
        f.Other.AddRange(q.Foreign.Where(r => r.Local));
        f.Fixed = q.Foreign.Where(r => !r.Local).ToList();
        return f;
    }

    // ---------- Adressen / Sperrbereiche ----------
    public static string[] TrustedServers(IEnumerable<FwRule> rules)
    {
        var d = rules.Select(r => r.Description).Distinct().ToList();
        if (d.Count == 1)
        {
            var m = Regex.Match(d[0], "^servers ([0-9a-fA-F.: ]+)$");
            if (m.Success) return m.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        }
        return Array.Empty<string>();
    }

    private static string Dotted(uint n) => $"{(n >> 24) & 255}.{(n >> 16) & 255}.{(n >> 8) & 255}.{n & 255}";
    private static string Num6(string a) => string.Concat(IPAddress.Parse(a).GetAddressBytes().Select(b => b.ToString("x2")));
    private static string Step6(string n, int by)
    {
        var bytes = Enumerable.Range(0, 16).Select(i => Convert.ToByte(n.Substring(i * 2, 2), 16)).ToArray();
        for (int i = 15; i >= 0; i--)
        {
            int v = bytes[i] + by;
            bytes[i] = (byte)((v + 256) % 256);
            if (v >= 0 && v <= 255) return string.Concat(bytes.Select(b => b.ToString("x2")));
        }
        return "";
    }
    private static string Text6(string n) => string.Join(":", Enumerable.Range(0, 8).Select(i => Convert.ToInt32(n.Substring(i * 4, 4), 16).ToString("x")));

    /// <summary>Alles außer diesem Rechner und den Server-Adressen, als Adressbereiche (Regeln nennen keine Ports).</summary>
    public static List<string> BlockedRanges(IEnumerable<string> servers)
    {
        var list = servers.ToList();
        var allowed = list.Where(s => !s.Contains(':')).Select(s =>
        {
            var b = IPAddress.Parse(s).GetAddressBytes();
            return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
        }).Distinct().OrderBy(x => x).ToList();
        var ranges = new List<string>();
        foreach (var (lo, hi) in new[] { (0UL, 2130706431UL), (2147483648UL, 4294967295UL) })
        {
            ulong low = lo, high = hi;
            foreach (var server in allowed)
            {
                if (server < low || server > high) continue;
                if (server > low) ranges.Add(Dotted((uint)low) + "-" + Dotted((uint)(server - 1)));
                low = server + 1UL;
            }
            if (low <= high) ranges.Add(Dotted((uint)low) + "-" + Dotted((uint)high));
        }
        var open6 = allowed.Select(s => "0064ff9b0000000000000000" + s.ToString("x8"))
            .Concat(list.Where(s => s.Contains(':')).Select(Num6)).Distinct().ToList();
        open6.Sort(StringComparer.Ordinal);
        var from = "00000000000000000000000000000002";
        foreach (var open in open6)
        {
            if (from == "") break;
            if (string.CompareOrdinal(open, from) < 0) continue;
            if (string.CompareOrdinal(open, from) > 0) ranges.Add(Text6(from) + "-" + Text6(Step6(open, -1)));
            from = Step6(open, 1);
        }
        if (from != "") ranges.Add(Text6(from) + "-ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff");
        return ranges;
    }

    /// <summary>Vertraute Server nach einem Beitritt: bisherige + eigene Adressen + vom Server gelistete.</summary>
    public static string[] TrustedUpdate(IEnumerable<string> trusted, IEnumerable<string> serverIps, List<string>? listed,
        IEnumerable<string> previous, IEnumerable<string> kept, IEnumerable<string> previousIps)
    {
        var ips = serverIps.ToList(); var keptL = kept.ToList();
        var candidates = previousIps.ToList();
        if (listed != null) candidates.AddRange(previous);
        var drop = candidates.Where(c => c != "" && (listed == null || !listed.Contains(c)) && !ips.Contains(c) && !keptL.Contains(c)).ToHashSet();
        return trusted.Concat(ips).Concat(listed ?? new List<string>())
            .Where(a => a != "" && !drop.Contains(a) && !a.StartsWith("127.") && a != "::1").Distinct().OrderBy(a => a, StringComparer.Ordinal).ToArray();
    }

    /// <summary>
    /// Kommt das Spiel mit den vorhandenen Regeln an den Server (und die von ihm gelisteten Adressen)? Vorschlag von Barrufet:
    /// Nur dann ist ein Administrator-Schritt nötig. Die Regeln sind Extras für mehr Privatsphäre; ob sie vom Launcher oder
    /// vom Skript stammen und ob eine .exe mehr oder weniger erfasst ist, spielt dafür keine Rolle. Fremde lokale Sperrregeln
    /// (nicht ROE2022-*) könnten den Server sperren und zählen deshalb als „nicht erreichbar“.
    /// </summary>
    public static bool ServerReachable(FwFolder folder, IEnumerable<string> needed, out string reason)
    {
        var need = needed.Where(a => a != "").Distinct().ToList();
        var roe = folder.Own.Concat(folder.Other.Where(r => r.Group.StartsWith("ROE2022-", StringComparison.Ordinal))).Where(r => r.Enabled).ToList();
        var foreign = folder.Other.Where(r => !r.Group.StartsWith("ROE2022-", StringComparison.Ordinal)).ToList();
        if (foreign.Count > 0) { reason = "other block rules: " + string.Join(", ", foreign.Select(r => r.DisplayName).Take(5)); return false; }
        foreach (var g in roe.GroupBy(r => r.Group))
        {
            var trusted = TrustedServers(g.ToList());
            var missing = need.Where(n => !trusted.Contains(n)).ToList();
            if (trusted.Length == 0 || missing.Count > 0)
            {
                reason = $"{g.Key} does not allow {string.Join(" ", trusted.Length == 0 ? need : missing)}";
                return false;
            }
        }
        reason = "";
        return true;
    }

    /// <summary>Warum die Regeln neu angelegt werden müssen (für das Protokoll; leer = aktuell).</summary>
    public static string OutdatedReason(List<FwRule> own, int programCount, IEnumerable<string> desired, List<FwRule> other)
    {
        var why = new List<string>();
        if (own.Count == 0) why.Add("no rules of this folder");
        else
        {
            if (own.Count != programCount) why.Add($"rule count {own.Count} != programs {programCount}");
            if (own.Any(r => !r.Enabled)) why.Add("disabled rule");
            var have = TrustedServers(own).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
            var want = desired.Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
            if (have.Count == 0 && own.Count > 0) why.Add("description not readable: " + string.Join(" | ", own.Select(r => r.Description).Distinct().Take(2)));
            else if (!have.SequenceEqual(want)) why.Add($"servers [{string.Join(" ", have)}] -> [{string.Join(" ", want)}]");
        }
        if (other.Count > 0) why.Add("other rules for the game: " + string.Join(", ", other.Select(r => $"{r.DisplayName} ({r.Group})").Take(5)));
        return string.Join("; ", why);
    }

    public static bool RulesCurrent(List<FwRule> own, int programCount, IEnumerable<string> desired)
    {
        if (own.Count == 0 || own.Count != programCount || own.Any(r => !r.Enabled)) return false;
        return string.Join(" ", TrustedServers(own).Distinct().OrderBy(x => x, StringComparer.Ordinal)) ==
               string.Join(" ", desired.Distinct().OrderBy(x => x, StringComparer.Ordinal));
    }

    // ---------- Administrator-Schritt ----------
    // Sicherheit: Der erhöhte Prozess führt keine Datei aus, die ein anderes Programm des Benutzers verändern könnte.
    // Skript und Plan werden als Befehlszeile (-EncodedCommand) übergeben; der Plan ist komprimiert (GZip, Base64).
    // Erste Anweisung: Module nur aus dem Windows-Ordner laden, nicht aus dem (beschreibbaren) PSModulePath des Benutzers.
    private const string StepScript = @"$env:PSModulePath=""$PSHOME\Modules""
$ErrorActionPreference='Stop'
try { $admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) } catch { $admin = $false }
if (-not $admin) { exit 3 }
try {
  $ms = New-Object IO.MemoryStream(,[Convert]::FromBase64String('__PLAN__'))
  $gz = New-Object IO.Compression.GZipStream($ms, [IO.Compression.CompressionMode]::Decompress)
  $plan = (New-Object IO.StreamReader($gz, [Text.Encoding]::UTF8)).ReadToEnd() | ConvertFrom-Json
} catch { exit 4 }
if (@($plan.Programs).Count -gt 0 -and $plan.Group -notmatch '^ROE2022-join-[0-9A-F]{12}$') { exit 4 }
$created = @()
try {
  $i = 0
  foreach ($program in @($plan.Programs)) {
    $name = '{0}-{1}' -f $plan.Prefix, $i; $i++
    New-NetFirewallRule -Name $name -DisplayName $name -Group $plan.Group -Description $plan.Description -Direction Outbound -Action Block -Program $program -RemoteAddress @($plan.Ranges) -Profile Any -Enabled True | Out-Null
    $created += $name
  }
} catch {
  foreach ($n in $created) { Remove-NetFirewallRule -Name $n -ErrorAction SilentlyContinue }
  exit 1
}
foreach ($n in @($plan.Remove)) { if ($n) { Remove-NetFirewallRule -Name $n -ErrorAction SilentlyContinue } }
exit 0
";

    public sealed class FwPlanData
    {
        public string Group { get; set; } = "";
        public string Prefix { get; set; } = "";
        public string Description { get; set; } = "";
        public List<string> Programs { get; set; } = new();
        public List<string> Ranges { get; set; } = new();
        public List<string> Remove { get; set; } = new();
    }

    private static string Compress(string json)
    {
        using var ms = new MemoryStream();
        using (var gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionLevel.Optimal, true))
            gz.Write(Encoding.UTF8.GetBytes(json));
        return Convert.ToBase64String(ms.ToArray());
    }

    public static async Task<StepResult> ElevatedAsync(FwPlanData plan)
    {
        ActivityLog.Sys($"Administrator step (Windows prompt): create {plan.Programs.Count} firewall rules, remove {plan.Remove.Count}");
        var script = StepScript.Replace("__PLAN__", Compress(JsonSerializer.Serialize(plan)));
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        if (encoded.Length > 31000) return new StepResult { Reason = "failed", Detail = "plan too large" };
        int code;
        try
        {
            var admin = IsAdministrator();
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
            {
                UseShellExecute = !admin, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
                Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded
            };
            if (!admin) { psi.Verb = "runas"; psi.ErrorDialogParentHandle = OwnerWindow; }
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("start failed");
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(180));
            try { await p.WaitForExitAsync(cts.Token); }
            catch (OperationCanceledException)
            {
                try { p.Kill(true); } catch { }
                return new StepResult { Reason = "failed", Detail = "timeout" };
            }
            code = p.ExitCode;
        }
        catch (Win32Exception ex)
        {
            return new StepResult { Reason = ex.NativeErrorCode == 1223 ? "declined" : "no-start", Detail = ex.Message };
        }
        catch (Exception ex) { return new StepResult { Reason = "no-start", Detail = ex.Message }; }
        if (code == 0) return new StepResult { Ok = true, Reason = "done" };
        if (code == 3) return new StepResult { Reason = "not-admin" };
        return new StepResult { Reason = "failed", Detail = $"exit {code}" };
    }

    public static Task<StepResult> SetFolderRulesAsync(List<string> programs, FwFolder folder, IEnumerable<string> trusted)
    {
        var t = trusted.ToList();
        return ElevatedAsync(new FwPlanData
        {
            Group = folder.Group,
            Prefix = $"{folder.Group}-{DateTime.UtcNow:yyMMddHHmmss}",
            Description = "servers " + string.Join(" ", t),
            Programs = programs,
            Ranges = BlockedRanges(t),
            Remove = folder.Own.Concat(folder.Other).Select(r => r.Name).Where(n => n != "").ToList()
        });
    }

    public static async Task RemoveRulesAsync(IEnumerable<FwRule> rules)
    {
        var names = rules.Select(r => r.Name).Where(n => n != "").ToList();
        if (names.Count == 0) return;
        var step = await ElevatedAsync(new FwPlanData { Remove = names });
        if (!step.Ok) throw new InvalidOperationException(Loc.T("fw_remove_failed", step.Note));
    }

    /// <summary>Codes der Abfrage (svc, off:Profil, nolocal:Profil) als zusammengefasste, lesbare Hinweise.</summary>
    public static List<string> DescribeProblems(IEnumerable<string> codes)
    {
        var lines = new List<string>(); var off = new List<string>(); var noLocal = new List<string>();
        foreach (var c in codes)
        {
            if (c == "svc") lines.Add(Loc.T("fw_q_svc"));
            else if (c.StartsWith("off:")) off.Add(c[4..]);
            else if (c.StartsWith("nolocal:")) noLocal.Add(c[8..]);
        }
        if (off.Count > 0) lines.Add(Loc.T("fw_q_off", string.Join(", ", off)));
        if (noLocal.Count > 0) lines.Add(Loc.T("fw_q_nolocal", string.Join(", ", noLocal)));
        return lines;
    }

    // ---------- Prüfung nach dem Schritt ----------
    public static async Task<FwCheck> CheckAsync(string client, List<string> programs, string[] wanted, bool rulesOn)
    {
        var group = $"ROE2022-join-{RoePaths.GroupId(client)}";
        var q = await QueryAsync(programs, group);
        var f = FolderRules(client, programs, q);
        var blocking = new List<FwRule>(f.Fixed);
        var left = new List<FwRule>(f.Other);
        if (!rulesOn) left.AddRange(f.Own);
        foreach (var r in left) blocking.Add(r.Local || r.Group == "" ? r : new FwRule { DisplayName = r.DisplayName, Program = r.Program, Direction = r.Direction, Local = true });

        var problems = new List<string>();
        if (rulesOn)
        {
            var want = string.Join(" ", wanted.Distinct().OrderBy(x => x, StringComparer.Ordinal));
            int missing = 0, off = 0, stale = 0;
            foreach (var program in programs)
            {
                var rules = q.Active.Where(r => string.Equals(r.Program, program, StringComparison.OrdinalIgnoreCase)).ToList();
                if (rules.Count == 0) { missing++; continue; }
                var on = rules.Where(r => r.Enabled).ToList();
                if (on.Count == 0) { off++; continue; }
                if (!on.Any(r => string.Join(" ", TrustedServers(new[] { r }).Distinct().OrderBy(x => x, StringComparer.Ordinal)) == want)) stale++;
            }
            if (missing > 0) problems.Add(Loc.T("fw_prob_missing", missing, programs.Count));
            if (off > 0) problems.Add(Loc.T("fw_prob_off", off));
            if (stale > 0) problems.Add(Loc.T("fw_prob_stale", stale, string.Join(", ", wanted)));
        }
        foreach (var r in blocking)
        {
            var where = r.Local ? Loc.T("fw_where_local") : Loc.T("fw_where_policy");
            var leaf = r.Program != "" ? Path.GetFileName(r.Program) : Loc.T("fw_game");
            problems.Add(Loc.T("fw_prob_block", where, leaf, r.Direction, r.DisplayName));
        }
        return new FwCheck { Problems = problems, Blocking = blocking };
    }

    public static string Advice(FwCheck check)
    {
        var lines = new List<string>();
        if (check.Blocking.Any(r => !r.Local)) lines.Add(Loc.T("fw_adv_policy"));
        lines.Add(Loc.T(IsAdministrator() ? "fw_adv_admin_running" : "fw_adv_admin_start"));
        lines.Add(Loc.T("fw_adv_off"));
        return string.Join("\n", lines);
    }

    /// <summary>Statusbericht für die Einstellungen.</summary>
    public static async Task<string> StatusAsync(string? client)
    {
        var sb = new StringBuilder();
        var programs = RoePaths.IsClient(client) ? GamePrograms(client!) : new List<string>();
        var q = await QueryAsync(programs, "ROE2022-join-" + (!string.IsNullOrEmpty(client) ? RoePaths.GroupId(client) : "none"));
        var problems = DescribeProblems(q.Problems);
        sb.AppendLine(problems.Count > 0 ? string.Join("\n", problems) : Loc.T("fw_st_ok"));
        var join = q.Roe.Where(r => r.Group.StartsWith("ROE2022-join-")).ToList();
        sb.AppendLine(Loc.T("fw_st_rules", join.Count, join.Select(r => r.Group).Distinct().Count()));
        if (programs.Count > 0 && client != null)
        {
            var f = FolderRules(client, programs, q);
            var trusted = TrustedServers(f.Own);
            sb.AppendLine(Loc.T("fw_st_folder", f.Own.Count, programs.Count, trusted.Length > 0 ? string.Join(", ", trusted) : Loc.T("fw_st_none")));
            if (f.Other.Count > 0) sb.AppendLine(Loc.T("fw_st_other", f.Other.Count));
            foreach (var r in f.Fixed) sb.AppendLine(Loc.T("fw_st_policy", Path.GetFileName(r.Program), r.DisplayName));
            foreach (var p in q.Others) sb.AppendLine(Loc.T("fw_st_otherfw", p));
        }
        return sb.ToString().TrimEnd();
    }

    public static async Task ResetAllAsync()
    {
        var q = await QueryAsync(new List<string>(), "ROE2022-join-none");
        AssertGameClosed(q.Roe.Select(r => r.Program).Where(p => p != "").Distinct());
        await RemoveRulesAsync(q.Roe);
    }
}
