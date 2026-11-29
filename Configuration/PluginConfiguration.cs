using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.MediaOrganizer.Configuration;

/// <summary>Namensvorlagen, wie bei MediaElch. Platzhalter: {title} {year} {imdb} {tvdb} {tmdb} {season} {episode} {episodeEnd} {episodeTitle}; Zahlen mit {season:00}.</summary>
public class PluginConfiguration : BasePluginConfiguration
{
    public string MovieFolderTemplate { get; set; } = "{title} ({year})";
    public string MovieFileTemplate { get; set; } = "{title} ({year})";
    public string SeriesFolderTemplate { get; set; } = "{title} ({year})";
    public string SeasonFolderTemplate { get; set; } = "Season {season:00}";
    public string EpisodeFileTemplate { get; set; } = "{title} - S{season:00}E{episode:00} - {episodeTitle}";

    /// <summary>Doppelpunkt im Titel ("Avengers: Endgame"): "Remove" = entfernen ("Avengers Endgame"), "SpaceDash" = " -" ("Avengers - Endgame"), "Dash" = "-" ("Avengers-Endgame").</summary>
    public string ColonMode { get; set; } = "Remove";

    /// <summary>Ersatztext für den Doppelpunkt, abgeleitet aus <see cref="ColonMode"/>.</summary>
    public string ColonReplacementText => ColonMode switch { "SpaceDash" => " -", "Dash" => "-", _ => string.Empty };

    /// <summary>Untertitel, .nfo und Bilder mit gleichem Dateinamen mitverschieben.</summary>
    public bool MoveSidecarFiles { get; set; } = true;

    /// <summary>Leere Quellordner nach dem Verschieben löschen (nie den Bibliotheksordner selbst).</summary>
    public bool RemoveEmptyFolders { get; set; } = true;
}
