// ManifestTool - erzeugt und signiert das Release-Manifest fuer den RoE Community Launcher.
//
//   dotnet run -- keygen <prefix>
//       -> <prefix>.private.key (GEHEIM halten, nie ins Repo!) und <prefix>.public.key
//          Den Inhalt von public.key in Config/launcher.json -> manifestPublicKey eintragen.
//
//   dotnet run -- build <gameDir> <manifest.json> --version 1.0.0 --base-url https://host/roe/1.0.0 [--authorized] [--note "Freigabe von ... am ..."]
//       -> hasht alle Dateien. Ohne --authorized bleibt "distributionAuthorized": false
//          (der Launcher lehnt solche Manifeste ab).
//
//   dotnet run -- sign <manifest.json> <prefix>.private.key
//       -> schreibt <manifest.json>.sig
//
// Hochladen: manifest.json, manifest.json.sig und alle Dateien unter base-url/<relativer Pfad>.
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

var utf8 = new UTF8Encoding(false); // ohne BOM
var jopt = new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

if (args.Length == 0) { Console.WriteLine("Befehle: keygen | build | sign (siehe Kopfkommentar in Program.cs)"); return 1; }

switch (args[0])
{
    case "keygen" when args.Length >= 2:
    {
        using var k = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        File.WriteAllText(args[1] + ".private.key", Convert.ToBase64String(k.ExportPkcs8PrivateKey()), utf8);
        File.WriteAllText(args[1] + ".public.key", Convert.ToBase64String(k.ExportSubjectPublicKeyInfo()), utf8);
        Console.WriteLine($"Geschrieben: {args[1]}.private.key (GEHEIM!) und {args[1]}.public.key");
        return 0;
    }
    case "build" when args.Length >= 3:
    {
        string dir = Path.GetFullPath(args[1]), outFile = args[2];
        string Opt(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : ""; }
        var version = Opt("--version"); var baseUrl = Opt("--base-url");
        if (version == "" || !baseUrl.StartsWith("https://")) { Console.Error.WriteLine("--version und --base-url (https) sind Pflicht."); return 1; }

        var files = new List<object>();
        foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
        {
            var rel = Path.GetRelativePath(dir, f).Replace('\\', '/');
            if (rel.EndsWith(".part") || rel == "roe-community-install.json") continue;
            using var fs = File.OpenRead(f);
            var hash = Convert.ToHexString(SHA256.HashData(fs));
            files.Add(new { path = rel, size = new FileInfo(f).Length, sha256 = hash });
            Console.WriteLine($"  {rel}");
        }
        var manifest = new
        {
            version,
            distributionAuthorized = args.Contains("--authorized"),
            authorizationNote = Opt("--note"),
            baseUrl,
            files
        };
        File.WriteAllText(outFile, JsonSerializer.Serialize(manifest, jopt), utf8);
        Console.WriteLine($"{files.Count} Dateien -> {outFile}" + (args.Contains("--authorized") ? "" : "  (NICHT freigegeben: distributionAuthorized=false)"));
        return 0;
    }
    case "sign" when args.Length >= 3:
    {
        using var k = ECDsa.Create();
        k.ImportPkcs8PrivateKey(Convert.FromBase64String(File.ReadAllText(args[2]).Trim()), out _);
        var sig = k.SignData(File.ReadAllBytes(args[1]), HashAlgorithmName.SHA256); // IEEE-P1363, wie im Launcher
        File.WriteAllText(args[1] + ".sig", Convert.ToBase64String(sig), utf8);
        Console.WriteLine($"Signatur: {args[1]}.sig");
        return 0;
    }
    default:
        Console.Error.WriteLine("Ungueltige Argumente."); return 1;
}
