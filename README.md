<p align="center"><img src="assets/logo.png" width="128" alt="Media Organizer"></p>

# Jellyfin Media Organizer

Renames movies and series using the Jellyfin metadata (IMDb/TVDB/TMDb) and sorts them into folders
inside their library folder (series: `Series/Season 01/...`). Target: Jellyfin 12.4 (.NET 10).

The UI follows the language set in Jellyfin (German or English; any other language falls back to English).

## Installation via plugin repository (recommended)
Jellyfin: Dashboard -> Plugins -> Repositories -> `+`, add the URL:

    https://raw.githubusercontent.com/kolbenhans/jellyfin-media-organizer/main/manifest.json

Then install "Media Organizer" from Plugins -> Catalog and restart Jellyfin.
Settings: Dashboard -> Plugins -> Media Organizer.

## Manual installation
`./build.sh` creates `dist/MediaOrganizer_<ver>/`; copy that folder to `<jellyfin-config>/plugins/` (Docker: `/config/plugins/`) and restart.

## Publishing a new version
Bump the version in `meta.json`, run `./build.sh`, commit and push `manifest.json`, then
`gh release create v<ver> dist/MediaOrganizer_<ver>.zip`. (Keep older versions in the manifest under `versions`.)

## Templates
Placeholders (names are case-insensitive; `<title>` as in MediaElch works too):

| Group | Placeholders |
|---|---|
| All | `{title}` `{year}` `{imdb}` `{tvdb}` `{tmdb}` `{originaltitle}` `{sorttitle}` `{director}` `{studio}` `{movieset}` |
| Series | `{showtitle}` `{season}` `{seasonname}` `{episode}` `{episodeend}` `{episodetitle}` `{episodeyear}` |
| File | `{resolution}` `{videocodec}` `{audiocodec}` `{channels}` `{audiolanguage}` `{subtitlelanguage}` `{partno}` |
| Conditions | `{bluray}` `{dvd}` `{3d}` (block form only) |

For episodes, `{title}` is the series title, `{episodetitle}` the episode title and `{year}` the series year.
Values come from the Jellyfin metadata (including .nfo files, as far as Jellyfin has imported them).

- Pad numbers: `{season:00}`. Case: `{title|lower}`, `{title|upper}`.
- Conditional text only if the value exists, like MediaElch: `{imdb} [imdbid-{imdb}]{/imdb}`.
- Missing values are dropped together with their empty brackets.
- Multi-part movies (`-part1`, `-part2`) use the part template with `{partno}`; additional versions (4K next to 1080p) use the version template with `{resolution}`.
- DVD/BluRay folders are renamed and moved as a whole.
- Sanitizing like MediaElch: `< > " / \ |` and `:` become spaces (colon handling is configurable), `? * $` are removed, leading dots are removed; optionally replace spaces with `.`/`_`/`-`.
- Case-only renames are done via a temporary name.

## Safety
Nothing is ever overwritten; if the target exists or names collide, the file is skipped. Targets always stay inside the library folder.
The preview changes nothing. After renaming, Jellyfin starts a library scan.

## Test
    cd tests/Selfcheck && dotnet run     # template and sidecar logic
