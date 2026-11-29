namespace Jellyfin.Plugin.MediaOrganizer.Logic;

/// <summary>Findet Begleitdateien einer Videodatei (Untertitel, nfo, Bilder).</summary>
public static class SidecarMatcher
{
    private static readonly HashSet<string> Ext = new(StringComparer.OrdinalIgnoreCase)
    {
        ".srt", ".ass", ".ssa", ".sub", ".idx", ".sup", ".vtt", ".nfo", ".jpg", ".jpeg", ".png", ".tbn", ".webp",
    };

    /// <summary>Liefert den Rest des Dateinamens nach dem Basisnamen (z. B. ".en.srt"), wenn die Datei zur Videodatei gehört, sonst null.</summary>
    public static string? Suffix(string videoBaseName, string candidateFileName)
    {
        if (!candidateFileName.StartsWith(videoBaseName, StringComparison.OrdinalIgnoreCase)) return null;
        var rest = candidateFileName.Substring(videoBaseName.Length);
        if (rest.Length < 2 || (rest[0] != '.' && rest[0] != '-')) return null;
        var ext = Path.GetExtension(rest);
        if (!Ext.Contains(ext)) return null;

        // Zwischen Basisname und Endung nur kurze Kennungen (".en", ".en.forced", "-poster"):
        // sonst wäre "Alien.Resurrection.srt" eine Begleitdatei von "Alien.mkv".
        var middle = rest.Substring(0, rest.Length - ext.Length);
        foreach (var part in middle.Split(new[] { '.', '-' }, StringSplitOptions.RemoveEmptyEntries))
            if (part.Length > 7) return null;
        return rest;
    }
}
