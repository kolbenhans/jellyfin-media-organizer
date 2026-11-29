using System.Text;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.MediaOrganizer.Logic;

/// <summary>Setzt Vorlagen wie "{title} ({year})" oder "S{season:00}E{episode:00}" zu Namen zusammen und macht sie dateisystemtauglich.</summary>
public static class TemplateEngine
{
    private static readonly Regex Token = new(@"\{(?<name>[A-Za-z]+)(?::(?<fmt>0+))?\}", RegexOptions.Compiled);

    public static string Render(string template, IReadOnlyDictionary<string, object?> values)
    {
        var s = Token.Replace(template, m =>
        {
            var name = m.Groups["name"].Value.ToLowerInvariant();
            if (!values.TryGetValue(name, out var v) || v is null) return string.Empty;
            if (v is int i && m.Groups["fmt"].Success) return i.ToString(m.Groups["fmt"].Value, System.Globalization.CultureInfo.InvariantCulture);
            return Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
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

    private static readonly char[] Invalid = { '<', '>', '"', '/', '\\', '|', '?', '*' };

    /// <summary>Ein einzelnes Pfadsegment (Ordner- oder Dateiname ohne Endung) bereinigen; Punkte am Ende nur bei Ordnern entfernen. Doppelpunkte werden durch <paramref name="colonReplacement"/> ersetzt (leer = entfernen).</summary>
    public static string SanitizeSegment(string s, string colonReplacement = "", bool trimTrailingDots = true)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
        {
            if (c == ':') sb.Append(colonReplacement);
            else if (Array.IndexOf(Invalid, c) >= 0 || char.IsControl(c)) continue;
            else sb.Append(c);
        }
        var r = Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        // Ordner: kein Punkt am Ende (Windows/SMB). Dateinamen: Punkt erlaubt, die Endung folgt ohnehin.
        if (trimTrailingDots) r = r.TrimEnd('.', ' ');
        return r is "." or ".." ? string.Empty : r;
    }
}
