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
Platzhalter: `{title}` `{year}` `{imdb}` `{tvdb}` `{tmdb}` `{season}` `{episode}` `{episodeEnd}` `{episodeTitle}`
Zahlen auffüllen: `{season:00}`.
Fehlende Werte fallen samt leerer Klammer weg. Mit ID im Ordnernamen: `{title} ({year}) [imdbid-{imdb}]`.

## Sicherheit
Es wird nie überschrieben; bei bestehender Zieldatei oder Namenskollision wird übersprungen. Ziele liegen immer im Bibliotheksordner.
Die Vorschau ändert nichts. Nach dem Umbenennen startet Jellyfin einen Bibliotheksscan.

## Test
    cd tests/Selfcheck && dotnet run     # Vorlagen- und Begleitdatei-Logik
