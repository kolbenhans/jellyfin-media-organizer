using Jellyfin.Plugin.MediaOrganizer.Logic;

static void Eq(string expected, string? actual, string what)
{
    if (expected != actual) { Console.WriteLine($"FAIL {what}: erwartet '{expected}', war '{actual}'"); Environment.Exit(1); }
}

var ep = new Dictionary<string, object?> { ["title"] = "Breaking Bad", ["year"] = 2008, ["season"] = 1, ["episode"] = 5, ["episodetitle"] = "Gray Matter" };
Eq("Breaking Bad - S01E05 - Gray Matter", TemplateEngine.Render("{title} - S{season:00}E{episode:00} - {episodeTitle}", ep), "Episode");
Eq("Season 01", TemplateEngine.Render("Season {season:00}", ep), "Season");
ep["episodetitle"] = null;
Eq("Breaking Bad - S01E05", TemplateEngine.Render("{title} - S{season:00}E{episode:00} - {episodeTitle}", ep), "ohne Episodentitel");
var mv = new Dictionary<string, object?> { ["title"] = "Alien", ["year"] = null, ["imdb"] = "tt0078748" };
Eq("Alien", TemplateEngine.Render("{title} ({year})", mv), "ohne Jahr");
Eq("Alien [imdbid-tt0078748]", TemplateEngine.Render("{title} ({year}) [imdbid-{imdb}]", mv), "imdb-Marker");
Eq("Star Wars Episode IV", TemplateEngine.SanitizeSegment("Star Wars: Episode IV"), "Doppelpunkt entfernen");
Eq("Star Wars - Episode IV", TemplateEngine.SanitizeSegment("Star Wars: Episode IV", " -"), "Doppelpunkt ersetzen");
Eq("300 Rise of an Empire", TemplateEngine.SanitizeSegment("300: Rise of an Empire"), "Zahl vor Doppelpunkt");
Eq("WhatIf", TemplateEngine.SanitizeSegment("What/If?"), "Sonderzeichen");
Eq("", TemplateEngine.SanitizeSegment(".."), "Punkte");
Eq("Mr Robot", TemplateEngine.SanitizeSegment("Mr Robot..."), "Endpunkte bei Ordnern");
Eq("Codename U.N.C.L.E.", TemplateEngine.SanitizeSegment("Codename U.N.C.L.E.", "", false), "Punkt am Ende bei Dateien");

Eq(".en.srt", SidecarMatcher.Suffix("Alien", "Alien.en.srt"), "Sidecar en");
Eq(".en.forced.srt", SidecarMatcher.Suffix("Alien", "Alien.en.forced.srt"), "Sidecar forced");
Eq("-poster.jpg", SidecarMatcher.Suffix("Alien", "Alien-poster.jpg"), "Poster");
Eq(".nfo", SidecarMatcher.Suffix("Alien", "Alien.nfo"), "nfo");
Eq("null", SidecarMatcher.Suffix("Alien", "Alien.Resurrection.srt") ?? "null", "fremder Film");
Eq("null", SidecarMatcher.Suffix("Alien", "Alien.mkv") ?? "null", "Video ist keine Begleitdatei");
Eq("null", SidecarMatcher.Suffix("Alien", "Aliens.srt") ?? "null", "Basisname nur Präfix");
Eq("S01E01 - 12 00 a.m.-1 00 a.m.", TemplateEngine.SanitizeSegment("S01E01 - 12:00 a.m.-1:00 a.m.", " ", false), "Doppelpunkt als Leerzeichen");
Eq("Avengers Endgame", TemplateEngine.SanitizeSegment("Avengers: Endgame", " "), "Doppelpunkt + Leerzeichen kollabiert");
Console.WriteLine("OK");
