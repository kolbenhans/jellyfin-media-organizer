using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.MediaOrganizer.Configuration;

/// <summary>Name templates, like MediaElch. See the README for placeholders; numbers with {season:00}, conditions {imdb}[imdbid-{imdb}]{/imdb}.</summary>
public class PluginConfiguration : BasePluginConfiguration
{
    public string MovieFolderTemplate { get; set; } = "{title} ({year})";
    public string MovieFileTemplate { get; set; } = "{title} ({year})";
    public string SeriesFolderTemplate { get; set; } = "{title} ({year})";
    public string SeasonFolderTemplate { get; set; } = "Season {season:00}";
    public string EpisodeFileTemplate { get; set; } = "{title} - S{season:00}E{episode:00} - {episodeTitle}";

    /// <summary>Multi-part movies (part 1, part 2 ...): {partno} is the part number.</summary>
    public string MoviePartFileTemplate { get; set; } = "{title} ({year}) - part{partno}";
    /// <summary>Additional versions of a movie (e.g. 4K next to 1080p). Must start like the folder name so Jellyfin merges them.</summary>
    public string MovieVersionFileTemplate { get; set; } = "{title} ({year}) - {resolution}";
    public string EpisodePartFileTemplate { get; set; } = "{title} - S{season:00}E{episode:00} - {episodeTitle} - part{partno}";
    public string EpisodeVersionFileTemplate { get; set; } = "{title} - S{season:00}E{episode:00} - {episodeTitle} - {resolution}";

    /// <summary>Replace spaces in names with this character (empty = keep spaces), e.g. "." or "_".</summary>
    public string SpaceReplacement { get; set; } = string.Empty;

    /// <summary>Colon in the title ("Avengers: Endgame"): "Space" = space ("12:00" -> "12 00", "Avengers: Endgame" -> "Avengers Endgame"), "Remove" = remove ("1200"), "SpaceDash" = " -" ("Avengers - Endgame"), "Dash" = "-" ("Avengers-Endgame").</summary>
    public string ColonMode { get; set; } = "Space";

    /// <summary>Replacement text for the colon, derived from <see cref="ColonMode"/>.</summary>
    public string ColonReplacementText => ColonMode switch { "SpaceDash" => " -", "Dash" => "-", "Space" => " ", _ => string.Empty };

    /// <summary>Replace dashes (– —) in titles with a normal hyphen: metadata often has "Title – Subtitle", files are usually named "Title - Subtitle".</summary>
    public bool NormalizeDashes { get; set; } = true;

    /// <summary>Replace ß in titles with "ss" (as MediaElch does on request: "Der große Wurf" -> "Der grosse Wurf").</summary>
    public bool ReplaceSharpS { get; set; }

    /// <summary>Also move subtitles, .nfo and images with the same file name.</summary>
    public bool MoveSidecarFiles { get; set; } = true;

    /// <summary>Delete empty source folders after moving (never the library folder itself).</summary>
    public bool RemoveEmptyFolders { get; set; } = true;
}
