<p align="center"><img src="assets/logo.png" width="128" alt="Media Organizer"></p>

# Jellyfin Media Organizer

Benennt Filme und Serien anhand der Jellyfin-Metadaten (IMDb/TVDB/TMDb) um und sortiert sie in Ordner,
innerhalb des jeweiligen Bibliotheksordners (Serien: `Serie/Season 01/...`). Zielversion: Jellyfin 12.4 (.NET 10).

## Installation über das Plugin-Repository (empfohlen)
Jellyfin: Dashboard -> Plugins -> Repositories -> `+`, URL eintragen:

    https://raw.githubusercontent.com/kolbenhans/jellyfin-media-organizer/main/manifest.json

Dann unter Plugins -> Katalog "Media Organizer" installieren und Jellyfin neu starten.
Einstellungen: Dashboard -> Plugins -> Media Organizer.

## Manuell
`./build.sh` erzeugt `dist/MediaOrganizer_<ver>/`; den Ordner nach `<jellyfin-config>/plugins/` kopieren (Docker: `/config/plugins/`), neu starten.

## Neue Version veröffentlichen
Version in `meta.json` erhöhen, `./build.sh`, `manifest.json` committen und pushen, dann
`gh release create v<ver> dist/MediaOrganizer_<ver>.zip`. (Ältere Versionen im Manifest unter `versions` stehen lassen.)

## Vorlagen
Platzhalter (Namen unabhängig von Groß-/Kleinschreibung; `<title>` wie bei MediaElch geht auch):

| Gruppe | Platzhalter |
|---|---|
| Alle | `{title}` `{year}` `{imdb}` `{tvdb}` `{tmdb}` `{originaltitle}` `{sorttitle}` `{director}` `{studio}` `{movieset}` |
| Serie | `{showtitle}` `{season}` `{seasonname}` `{episode}` `{episodeend}` `{episodetitle}` `{episodeyear}` |
| Datei | `{resolution}` `{videocodec}` `{audiocodec}` `{channels}` `{audiolanguage}` `{subtitlelanguage}` `{partno}` |
| Bedingungen | `{bluray}` `{dvd}` `{3d}` (nur als Block) |

Bei Episoden ist `{title}` der Serientitel, `{episodetitle}` der Titel der Folge, `{year}` das Jahr der Serie.
Werte kommen aus den Jellyfin-Metadaten (also auch aus .nfo-Dateien, soweit Jellyfin sie eingelesen hat).

- Zahlen auffüllen: `{season:00}`. Groß/klein: `{title|lower}`, `{title|upper}`.
- Bedingter Text nur bei vorhandenem Wert, wie bei MediaElch: `{imdb} [imdbid-{imdb}]{/imdb}`.
- Fehlende Werte fallen samt leerer Klammer weg.
- Mehrteilige Filme (`-part1`, `-part2`) nutzen die Teile-Vorlage mit `{partno}`; zusätzliche Versionen (4K neben 1080p) die Versions-Vorlage mit `{resolution}`.
- DVD-/BluRay-Ordner werden als Ganzes umbenannt und verschoben.
- Bereinigung wie MediaElch: `< > " / \ |` und `:` werden zu Leerzeichen (Doppelpunkt wählbar), `? * $` entfernt, Punkte am Anfang entfernt; optional Leerzeichen durch `.`/`_`/`-` ersetzen.
- Reine Groß-/Kleinschreibungsänderungen werden über einen Zwischennamen umgesetzt.

## Sicherheit
Es wird nie überschrieben; bei bestehender Zieldatei oder Namenskollision wird übersprungen. Ziele liegen immer im Bibliotheksordner.
Die Vorschau ändert nichts. Nach dem Umbenennen startet Jellyfin einen Bibliotheksscan.

## Test
    cd tests/Selfcheck && dotnet run     # Vorlagen- und Begleitdatei-Logik
