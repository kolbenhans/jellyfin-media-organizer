namespace Jellyfin.Plugin.MediaOrganizer.Logic;

/// <summary>Findet Begleitdateien einer Videodatei (Untertitel, nfo, Bilder).</summary>
public static class SidecarMatcher
{
    private static readonly HashSet<string> Ext = new(StringComparer.OrdinalIgnoreCase)
    {
        ".srt", ".ass", ".ssa", ".sub", ".idx", ".sup", ".vtt", ".nfo", ".jpg", ".jpeg", ".png", ".tbn", ".webp",
    };

    /// <summary>Returns the rest of the file name after the base name (e.g. ".en.srt") if the file belongs to the video file, otherwise null.</summary>
    public static string? Suffix(string videoBaseName, string candidateFileName)
    {
        if (!candidateFileName.StartsWith(videoBaseName, StringComparison.OrdinalIgnoreCase)) return null;
        var rest = candidateFileName.Substring(videoBaseName.Length);
        if (rest.Length < 2 || (rest[0] != '.' && rest[0] != '-')) return null;
        var ext = Path.GetExtension(rest);
        if (!Ext.Contains(ext)) return null;

        // Only short tags between base name and extension (".en", ".en.forced", "-poster"):
        // otherwise "Alien.Resurrection.srt" would be a sidecar of "Alien.mkv".
        var middle = rest.Substring(0, rest.Length - ext.Length);
        foreach (var part in middle.Split(new[] { '.', '-' }, StringSplitOptions.RemoveEmptyEntries))
            if (part.Length > 7) return null;
        return rest;
    }
}
