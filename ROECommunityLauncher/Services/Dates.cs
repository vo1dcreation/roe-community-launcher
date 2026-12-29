using System.Globalization;
using System.Text.RegularExpressions;

namespace ROECommunityLauncher.Services;

/// <summary>Anzeige von Datum und Uhrzeit nach der Sprache des Launchers, nie nach Windows. Uhrzeit immer 24 Stunden.</summary>
public static class Dates
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static CultureInfo Culture(string lang) => CultureInfo.GetCultureInfo(lang switch { "zh" => "zh-CN", "ar" => "ar-AE", _ => lang });

    // Datum mit Jahr; Englisch mit Monatsnamen aus InvariantCulture („Sep“, nicht „Sept“)
    public static string Day(DateTime date, string? lang = null) => (lang ?? Loc.Lang) switch
    {
        "de" or "ru" => date.ToString("dd'.'MM'.'yyyy", Inv),
        "zh" => date.ToString("yyyy'/'MM'/'dd", Inv),
        "ar" => date.ToString("d", Culture("ar")),
        _ => date.ToString("d MMM yyyy", Inv)
    };

    // Wochentag, Tag und Monat ohne Jahr
    public static string DayShort(DateTime date, string? lang = null)
    {
        var l = lang ?? Loc.Lang;
        return l switch
        {
            "de" => $"{date.ToString("ddd", Culture(l)).TrimEnd('.')}, {date.ToString("dd'.'MM'.'", Inv)}",
            "ru" => $"{date.ToString("ddd", Culture(l))}, {date.ToString("dd'.'MM", Inv)}",
            "zh" => $"{date.ToString("ddd", Culture(l))} {date.ToString("MM'/'dd", Inv)}",
            "ar" => $"{date.ToString("ddd", Culture(l))}, {date.ToString(Regex.Replace(Culture(l).DateTimeFormat.ShortDatePattern, "[^Md]*y+[^Md]*", ""), Culture(l))}",
            _ => date.ToString("ddd, d MMM", Inv)
        };
    }

    // Wochentag und Datum mit Jahr
    public static string Weekday(DateTime date, string? lang = null)
    {
        var l = lang ?? Loc.Lang;
        return $"{date.ToString("ddd", l is "de" or "zh" or "ru" or "ar" ? Culture(l) : Inv).TrimEnd('.')}, {Day(date, l)}"; // je nach Windows „Di“ oder „Di.“
    }

    public static string MonthYear(DateTime date, string? lang = null)
    {
        var l = lang ?? Loc.Lang;
        return date.ToString("MMMM yyyy", l is "de" or "zh" or "ru" or "ar" ? Culture(l) : Inv);
    }

    public static string Time(DateTime time) => time.ToString("HH':'mm", Inv);
    public static string TimeSeconds(DateTime time) => time.ToString("HH':'mm':'ss", Inv);
    public static string Stamp(DateTime when, string? lang = null) => $"{Day(when, lang)} {Time(when)}";

    // DateTimeOffset wird in der Ortszeit des Spielers angezeigt
    public static string Day(DateTimeOffset when, string? lang = null) => Day(when.LocalDateTime, lang);
    public static string DayShort(DateTimeOffset when, string? lang = null) => DayShort(when.LocalDateTime, lang);
    public static string Weekday(DateTimeOffset when, string? lang = null) => Weekday(when.LocalDateTime, lang);
    public static string Time(DateTimeOffset when) => Time(when.LocalDateTime);
    public static string TimeSeconds(DateTimeOffset when) => TimeSeconds(when.LocalDateTime);
    public static string Stamp(DateTimeOffset when, string? lang = null) => Stamp(when.LocalDateTime, lang);
}
