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
Eq("What If", TemplateEngine.SanitizeSegment("What/If?"), "Sonderzeichen wie MediaElch");
Eq("AAP Rocky", TemplateEngine.SanitizeSegment("A$AP Rocky"), "Dollar entfernt");
Eq("hidden", TemplateEngine.SanitizeSegment(".hidden"), "Punkt am Anfang");
Eq("", TemplateEngine.SanitizeSegment(".."), "Punkte");
Eq("Mr Robot", TemplateEngine.SanitizeSegment("Mr Robot..."), "Endpunkte bei Ordnern");
Eq("Codename U.N.C.L.E.", TemplateEngine.SanitizeSegment("Codename U.N.C.L.E.", "", false), "Punkt am Ende bei Dateien");

Eq(".en.srt", SidecarMatcher.Suffix("Alien", "Alien.en.srt"), "Sidecar en");
Eq(".en.forced.srt", SidecarMatcher.Suffix("Alien", "Alien.en.forced.srt"), "Sidecar forced");
Eq("-poster.jpg", SidecarMatcher.Suffix("Alien", "Alien-poster.jpg"), "Poster");
Eq(".nfo", SidecarMatcher.Suffix("Alien", "Alien.nfo"), "nfo");
Eq("null", SidecarMatcher.Suffix("Alien", "Alien.Resurrection.srt") ?? "null", "other movie");
Eq("null", SidecarMatcher.Suffix("Alien", "Alien.mkv") ?? "null", "Video ist keine Begleitdatei");
Eq("null", SidecarMatcher.Suffix("Alien", "Aliens.srt") ?? "null", "base name is only a prefix");
Eq("S01E01 - 12 00 a.m.-1 00 a.m.", TemplateEngine.SanitizeSegment("S01E01 - 12:00 a.m.-1:00 a.m.", " ", false), "Doppelpunkt als Leerzeichen");
Eq("Avengers Endgame", TemplateEngine.SanitizeSegment("Avengers: Endgame", " "), "Doppelpunkt + Leerzeichen kollabiert");
// Conditional blocks, functions, MediaElch notation
var m2 = new Dictionary<string, object?> { ["title"] = "Alien", ["year"] = 1979, ["imdb"] = "tt1", ["tmdb"] = null, ["bluray"] = true, ["dvd"] = false, ["resolution"] = "1080p" };
Eq("Alien [imdbid-tt1]", TemplateEngine.Render("{title}{imdb} [imdbid-{imdb}]{/imdb}{tmdb} [tmdbid-{tmdb}]{/tmdb}", m2), "Bedingung");
Eq("Alien BluRay", TemplateEngine.Render("{title}{bluray} BluRay{/bluray}{dvd} DVD{/dvd}", m2), "bool-Bedingung");
Eq("Alien (1979)", TemplateEngine.Render("<title> (<year>)", m2), "MediaElch-Winkelklammern");
Eq("alien ALIEN", TemplateEngine.Render("{title|lower} {title|upper}", m2), "Funktionen");
Eq("Alien 1080p", TemplateEngine.Render("{title}{imdb} {resolution}{/imdb}", m2), "Block mit Wert");
Eq("Alien (1979) 1080p", TemplateEngine.Render("{title}{tmdb} X{/tmdb} ({year}) {resolution}", m2), "Block unwahr verschwindet");
Console.WriteLine("OK");
