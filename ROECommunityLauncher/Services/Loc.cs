using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace ROECommunityLauncher.Services;

/// <summary>Mehrsprachigkeit (Deutsch, Englisch, Chinesisch, Russisch). Fehlende Texte fallen auf Englisch, dann Deutsch zurück.</summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc I { get; } = new();
    public event PropertyChangedEventHandler? PropertyChanged;
    public static event Action? Changed;
    public static string Lang { get; private set; } = "en";

    public static readonly (string Code, string Name)[] Languages =
        { ("de", "DEUTSCH"), ("en", "ENGLISH"), ("zh", "中文"), ("ru", "РУССКИЙ") };

    /// <summary>Für XAML-Bindungen über {loc:T key}.</summary>
    public string this[string key] => T(key);

    public static string T(string key, params object[] args)
    {
        var table = Lang switch { "de" => Strings.De, "zh" => Strings.Zh, "ru" => Strings.Ru, _ => Strings.En };
        if (!table.TryGetValue(key, out var text) && !Strings.En.TryGetValue(key, out text) && !Strings.De.TryGetValue(key, out text))
            text = key;
        if (args.Length == 0) return text;
        try { return string.Format(CultureInfo.CurrentCulture, text, args); }
        catch (FormatException) { return text; }
    }

    /// <summary>Gespeicherte Wahl, sonst Windows-Anzeigesprache (de, zh, ru), sonst Englisch.</summary>
    public static string Detect(string? configured)
    {
        if (Languages.Any(l => l.Code == configured)) return configured!;
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch { "de" => "de", "zh" => "zh", "ru" => "ru", _ => "en" };
    }

    public static void Set(string lang)
    {
        Lang = Languages.Any(l => l.Code == lang) ? lang : "en";
        I.PropertyChanged?.Invoke(I, new PropertyChangedEventArgs(Binding.IndexerName));
        Changed?.Invoke();
    }
}

/// <summary>XAML: Text="{loc:T key}" mit xmlns:loc="clr-namespace:ROECommunityLauncher.Services". Aktualisiert sich beim Sprachwechsel.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TExtension : MarkupExtension
{
    public string Key { get; set; } = "";
    public TExtension() { }
    public TExtension(string key) { Key = key; }

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]") { Source = Loc.I, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}
