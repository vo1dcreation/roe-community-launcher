namespace ROECommunityLauncher.Services;

/// <summary>Richtungsmarken für gemischte Texte (Namen, Zahlen, Datum). WPF kennt die Isolierzeichen U+2066..2069 nicht.</summary>
public static class Bidi
{
    // Starke Marke in Richtung der Oberfläche: nach jedem Spielernamen und vor dem Datum
    public static string Mark(string? lang = null) => (lang ?? Loc.Lang) == "ar" ? "\u200F" : "\u200E";

    public static string Name(string name, string? lang = null) => name + Mark(lang);

    // Von links nach rechts zusammenhalten („#8“, „ROE-OS (roe-os.de)“)
    public static string Ltr(string s) => "\u200E" + s + "\u200E";
}
