using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.MediaOrganizer.Configuration;

/// <summary>Namensvorlagen, wie bei MediaElch. Platzhalter siehe README; Zahlen mit {season:00}, Bedingung {imdb}[imdbid-{imdb}]{/imdb}.</summary>
public class PluginConfiguration : BasePluginConfiguration
{
    public string MovieFolderTemplate { get; set; } = "{title} ({year})";
    public string MovieFileTemplate { get; set; } = "{title} ({year})";
    public string SeriesFolderTemplate { get; set; } = "{title} ({year})";
    public string SeasonFolderTemplate { get; set; } = "Season {season:00}";
    public string EpisodeFileTemplate { get; set; } = "{title} - S{season:00}E{episode:00} - {episodeTitle}";

    /// <summary>Mehrteilige Filme (Teil 1, Teil 2 ...): {partno} ist die Nummer des Teils.</summary>
    public string MoviePartFileTemplate { get; set; } = "{title} ({year}) - part{partno}";
    /// <summary>Zusätzliche Versionen eines Films (z. B. 4K neben 1080p). Muss wie der Ordnername beginnen, damit Jellyfin sie zusammenführt.</summary>
    public string MovieVersionFileTemplate { get; set; } = "{title} ({year}) - {resolution}";
    public string EpisodePartFileTemplate { get; set; } = "{title} - S{season:00}E{episode:00} - {episodeTitle} - part{partno}";
    public string EpisodeVersionFileTemplate { get; set; } = "{title} - S{season:00}E{episode:00} - {episodeTitle} - {resolution}";

    /// <summary>Leerzeichen in Namen durch dieses Zeichen ersetzen (leer = Leerzeichen lassen), z. B. "." oder "_".</summary>
    public string SpaceReplacement { get; set; } = string.Empty;

    /// <summary>Doppelpunkt im Titel ("Avengers: Endgame"): "Space" = Leerzeichen ("12:00" -> "12 00", "Avengers: Endgame" -> "Avengers Endgame"), "Remove" = entfernen ("1200"), "SpaceDash" = " -" ("Avengers - Endgame"), "Dash" = "-" ("Avengers-Endgame").</summary>
    public string ColonMode { get; set; } = "Space";

    /// <summary>Ersatztext für den Doppelpunkt, abgeleitet aus <see cref="ColonMode"/>.</summary>
    public string ColonReplacementText => ColonMode switch { "SpaceDash" => " -", "Dash" => "-", "Space" => " ", _ => string.Empty };

    /// <summary>Gedankenstriche (– —) in Titeln durch einen normalen Bindestrich ersetzen: Metadaten liefern oft "Titel – Untertitel", Dateien heißen meist "Titel - Untertitel".</summary>
    public bool NormalizeDashes { get; set; } = true;

    /// <summary>ß in Titeln durch "ss" ersetzen (wie es MediaElch auf Wunsch tut: "Der große Wurf" -> "Der grosse Wurf").</summary>
    public bool ReplaceSharpS { get; set; }

    /// <summary>Untertitel, .nfo und Bilder mit gleichem Dateinamen mitverschieben.</summary>
    public bool MoveSidecarFiles { get; set; } = true;

    /// <summary>Leere Quellordner nach dem Verschieben löschen (nie den Bibliotheksordner selbst).</summary>
    public bool RemoveEmptyFolders { get; set; } = true;
}
