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

    /// <summary>Ersatz für Doppelpunkte im Titel ("Avengers: Endgame"). Leer = entfernen ("Avengers Endgame"), z. B. " -" ergibt "Avengers - Endgame".</summary>
    public string ColonReplacement { get; set; } = string.Empty;

    /// <summary>Untertitel, .nfo und Bilder mit gleichem Dateinamen mitverschieben.</summary>
    public bool MoveSidecarFiles { get; set; } = true;

    /// <summary>Leere Quellordner nach dem Verschieben löschen (nie den Bibliotheksordner selbst).</summary>
    public bool RemoveEmptyFolders { get; set; } = true;
}
