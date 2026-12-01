using System.Text;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.MediaOrganizer.Logic;

/// <summary>
/// Setzt Vorlagen zu Namen zusammen und macht sie dateisystemtauglich.
/// Syntax: {title}, {season:00}, {title|lower}|{title|upper}, bedingte Blöcke {imdb} [imdbid-{imdb}] {/imdb}.
/// Zur Gewöhnung an MediaElch wird &lt;title&gt; wie {title} behandelt.
/// </summary>
public static class TemplateEngine
{
    private static readonly Regex Token = new(@"\{(?<name>[A-Za-z0-9]+)(?::(?<fmt>0+))?(?:\|(?<fn>[A-Za-z]+))?\}", RegexOptions.Compiled);
    private static readonly Regex Block = new(@"\{(?<name>[A-Za-z0-9]+)\}(?<body>(?:(?!\{/\k<name>\}).)*?)\{/\k<name>\}", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
    private static readonly Regex Angle = new(@"<([A-Za-z0-9]+)>", RegexOptions.Compiled);

    /// <summary>Ein Wert zählt als "vorhanden" (Bedingung erfüllt), wenn er nicht null/leer und bei bool wahr ist.</summary>
    public static bool Truthy(object? v) => v switch
    {
        null => false,
        bool b => b,
        string s => !string.IsNullOrWhiteSpace(s),
        _ => true,
    };

    public static string Render(string template, IReadOnlyDictionary<string, object?> values)
    {
        var s = Angle.Replace(template, "{$1}");

        // Bedingte Blöcke von innen nach außen auflösen
        for (var i = 0; i < 10 && Block.IsMatch(s); i++)
            s = Block.Replace(s, m => values.TryGetValue(m.Groups["name"].Value.ToLowerInvariant(), out var v) && Truthy(v) ? m.Groups["body"].Value : string.Empty);

        s = Token.Replace(s, m =>
        {
            var name = m.Groups["name"].Value.ToLowerInvariant();
            if (!values.TryGetValue(name, out var v) || v is null or bool) return string.Empty;
            var text = v is int i && m.Groups["fmt"].Success
                ? i.ToString(m.Groups["fmt"].Value, System.Globalization.CultureInfo.InvariantCulture)
                : Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
            return m.Groups["fn"].Value.ToLowerInvariant() switch { "lower" => text.ToLowerInvariant(), "upper" => text.ToUpperInvariant(), _ => text };
        });
        return Tidy(s);
    }

    /// <summary>Räumt Reste fehlender Werte auf: leere Klammern, doppelte Leerzeichen, hängende " - ".</summary>
    public static string Tidy(string s)
    {
        s = Regex.Replace(s, @"\(\s*\)|\[\s*\]", string.Empty);
        s = Regex.Replace(s, @"\s+", " ");
        s = Regex.Replace(s, @"(\s-)+\s*$", string.Empty);   // "Titel - " am Ende (fehlender Episodentitel)
        s = Regex.Replace(s, @"\s+-\s+-\s+", " - ");
        return s.Trim();
    }

    // Wie MediaElch (Helper::sanitizeFileName): "< > : \" / \ |" -> Leerzeichen, "? * $" entfernen, Punkte am Anfang entfernen.
    private const string ToSpace = "<>\"/\\|";
    private const string ToNothing = "?*$";

    /// <summary>
    /// Ein einzelnes Pfadsegment (Ordner- oder Dateiname ohne Endung) bereinigen; Punkte am Ende nur bei Ordnern entfernen.
    /// Doppelpunkte werden durch <paramref name="colonReplacement"/> ersetzt (leer = entfernen).
    /// </summary>
    public static string SanitizeSegment(string s, string colonReplacement = "", bool trimTrailingDots = true)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
        {
            if (c == ':') sb.Append(colonReplacement);
            else if (ToSpace.IndexOf(c) >= 0) sb.Append(' ');
            else if (ToNothing.IndexOf(c) >= 0 || char.IsControl(c)) continue;
            else sb.Append(c);
        }
        var r = Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        r = r.TrimStart('.', ' ');   // sonst wäre die Datei unter Linux versteckt
        // Ordner: kein Punkt am Ende (Windows/SMB). Dateinamen: Punkt erlaubt, die Endung folgt ohnehin.
        if (trimTrailingDots) r = r.TrimEnd('.', ' ');
        return r;
    }
}
