using System.Text;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.MediaOrganizer.Logic;

/// <summary>
/// Builds names from templates and makes them file-system safe.
/// Syntax: {title}, {season:00}, {title|lower}|{title|upper}, conditional blocks {imdb} [imdbid-{imdb}] {/imdb}.
/// For MediaElch users, &lt;title&gt; is treated like {title}.
/// </summary>
public static class TemplateEngine
{
    private static readonly Regex Token = new(@"\{(?<name>[A-Za-z0-9]+)(?::(?<fmt>0+))?(?:\|(?<fn>[A-Za-z]+))?\}", RegexOptions.Compiled);
    private static readonly Regex Block = new(@"\{(?<name>[A-Za-z0-9]+)\}(?<body>(?:(?!\{/\k<name>\}).)*?)\{/\k<name>\}", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
    private static readonly Regex Angle = new(@"<([A-Za-z0-9]+)>", RegexOptions.Compiled);

    /// <summary>A value counts as "present" (condition met) if it is not null/empty and, for bool, true.</summary>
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

        // Resolve conditional blocks from the inside out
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

    /// <summary>Cleans up leftovers of missing values: empty brackets, double spaces, dangling " - ".</summary>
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
    /// Sanitize a single path segment (folder or file name without extension); trailing dots are only removed for folders.
    /// Colons are replaced by <paramref name="colonReplacement"/> (empty = remove).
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
        r = r.TrimStart('.', ' ');   // otherwise the file would be hidden on Linux
        // Folders: no trailing dot (Windows/SMB). File names: dot allowed, the extension follows anyway.
        if (trimTrailingDots) r = r.TrimEnd('.', ' ');
        return r;
    }
}
