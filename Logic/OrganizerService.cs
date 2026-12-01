using Jellyfin.Data.Enums;
using Jellyfin.Plugin.MediaOrganizer.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.MediaOrganizer.Logic;

public sealed record SidecarMove(string Source, string Target);

public sealed record PlanEntry(string Kind, string Item, string Source, string Target, string Status, string? Reason, List<SidecarMove> Sidecars, bool IsDirectory = false);

public sealed class RunResult
{
    public bool DryRun { get; init; }
    public int Moved { get; set; }
    public int Unchanged { get; set; }
    public int Skipped { get; set; }
    public List<PlanEntry> Entries { get; } = new();
    public List<string> Errors { get; } = new();
}

/// <summary>Plant für Filme und Episoden der Bibliothek neue Pfade aus den Jellyfin-Metadaten (IMDb/TVDB/TMDb) und führt sie aus.</summary>
public sealed class OrganizerService
{
    private readonly ILibraryManager _library;
    private readonly ILibraryMonitor _monitor;
    private readonly IMediaSourceManager _media;
    private readonly ILogger _log;

    public OrganizerService(ILibraryManager library, ILibraryMonitor monitor, IMediaSourceManager media, ILogger log)
    {
        _library = library;
        _monitor = monitor;
        _media = media;
        _log = log;
    }

    public RunResult Run(string? libraryId, bool dryRun, PluginConfiguration cfg)
    {
        var result = new RunResult { DryRun = dryRun };

        var roots = _library.GetVirtualFolders()
            .SelectMany(f => f.Locations ?? Array.Empty<string>())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar))
            .ToList();

        var query = new InternalItemsQuery
        {
            IncludeItemTypes = new[] { BaseItemKind.Movie, BaseItemKind.Episode },
            Recursive = true,
            IsVirtualItem = false,
        };
        if (!string.IsNullOrWhiteSpace(libraryId) && Guid.TryParse(libraryId, out var parent)) query.ParentId = parent;

        var seenSources = new HashSet<string>(StringComparer.Ordinal);
        var plannedTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in _library.GetItemList(query).OrderBy(i => i.Path, StringComparer.OrdinalIgnoreCase))
        {
            foreach (var entry in PlanItem(item, roots, cfg, seenSources, plannedTargets))
            {
                result.Entries.Add(entry);
                switch (entry.Status)
                {
                    case "move": break;
                    case "unchanged": result.Unchanged++; break;
                    default: result.Skipped++; break;
                }
            }
        }

        if (!dryRun)
        {
            RenameFolders(result, roots);
            foreach (var e in result.Entries.Where(e => e.Status == "move").ToList())
            {
                try
                {
                    Execute(e);
                    result.Moved++;
                    if (cfg.RemoveEmptyFolders) CleanupEmpty(Path.GetDirectoryName(e.Source)!, roots);
                }
                catch (Exception ex)
                {
                    result.Errors.Add($"{e.Source}: {ex.Message}");
                    _log.LogError(ex, "MediaOrganizer: Verschieben von {Source} fehlgeschlagen", e.Source);
                }
            }
            if (cfg.MoveSidecarFiles) MoveLeftovers(result.Entries, roots, cfg);
            if (result.Moved > 0) _library.QueueLibraryScan();
        }
        else
        {
            result.Moved = result.Entries.Count(e => e.Status == "move");
        }

        return result;
    }

    private List<PlanEntry> PlanItem(BaseItem item, List<string> roots, PluginConfiguration cfg, HashSet<string> seenSources, HashSet<string> plannedTargets)
    {
        var list = new List<PlanEntry>();
        var source = item.Path;
        if (string.IsNullOrWhiteSpace(source) || !seenSources.Add(source)) return list;   // gleiche Datei nur einmal planen

        var video = item as Video;
        // Zweitversion (z. B. 4K neben 1080p): Titel, Jahr usw. kommen vom Haupteintrag
        var isVersion = video?.PrimaryVersionId.HasValue == true;
        var valueItem = isVersion && _library.GetItemById(video!.PrimaryVersionId!.Value) is { } primary ? primary : item;
        var isEpisode = valueItem is Episode;
        var kind = isEpisode ? "Episode" : "Film";
        var label = valueItem is Episode e0 ? $"{e0.SeriesName} S{e0.ParentIndexNumber:00}E{e0.IndexNumber:00}" : valueItem.Name;

        // DVD-/BluRay-Ordner: der Ordner selbst wird umbenannt und verschoben, nie sein Inhalt
        var isDisc = video is not null && video.VideoType is VideoType.Dvd or VideoType.BluRay && Directory.Exists(source);
        if (!isDisc && !File.Exists(source)) { list.Add(Skip(kind, label, source, "Datei fehlt oder keine einzelne Videodatei")); return list; }

        var root = roots.Where(r => source.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                        .OrderByDescending(r => r.Length).FirstOrDefault();
        if (root is null) { list.Add(Skip(kind, label, source, "liegt in keinem Bibliotheksordner")); return list; }

        // Teile eines mehrteiligen Films/einer Folge (-part1, -part2): Hauptdatei zuerst
        var parts = new List<string> { source };
        if (!isDisc && video is not null) { parts.AddRange(video.AdditionalParts); foreach (var extra in video.AdditionalParts) seenSources.Add(extra); }
        var multi = parts.Count > 1;

        var template = isEpisode
            ? (multi ? cfg.EpisodePartFileTemplate : isVersion ? cfg.EpisodeVersionFileTemplate : cfg.EpisodeFileTemplate)
            : (multi ? cfg.MoviePartFileTemplate : isVersion ? cfg.MovieVersionFileTemplate : cfg.MovieFileTemplate);

        // Teure Abfragen (Streams, Personen) nur, wenn eine der benutzten Vorlagen den Platzhalter braucht
        var used = string.Join(' ', template, isEpisode ? cfg.SeriesFolderTemplate + cfg.SeasonFolderTemplate : cfg.MovieFolderTemplate);
        var v = Values(valueItem, item, video, used, out var skipReason);
        if (skipReason is not null) { list.Add(Skip(kind, label, source, skipReason)); return list; }

        string dirPath;
        if (isEpisode)
        {
            var seriesDir = Clean(cfg.SeriesFolderTemplate, v, cfg, false);
            var seasonDir = Clean(cfg.SeasonFolderTemplate, v, cfg, false);
            if (seriesDir.Length == 0 || seasonDir.Length == 0) { list.Add(Skip(kind, label, source, "Vorlage ergibt einen leeren Namen")); return list; }
            dirPath = Path.Combine(root, seriesDir, seasonDir);
        }
        else
        {
            var movieDir = Clean(cfg.MovieFolderTemplate, v, cfg, false);
            if (movieDir.Length == 0) { list.Add(Skip(kind, label, source, "Vorlage ergibt einen leeren Namen")); return list; }
            dirPath = Path.Combine(root, movieDir);
        }

        for (var i = 0; i < parts.Count; i++)
        {
            var partSource = parts[i];
            var partLabel = multi ? $"{label} (Teil {i + 1})" : label;
            v["partno"] = multi ? i + 1 : null;
            var fileBase = Clean(template, v, cfg, true);
            if (fileBase.Length == 0) { list.Add(Skip(kind, partLabel, partSource, "Vorlage ergibt einen leeren Namen")); continue; }
            if (!isDisc && !File.Exists(partSource)) { list.Add(Skip(kind, partLabel, partSource, "Datei fehlt")); continue; }

            string target;
            if (isDisc) target = isEpisode ? Path.Combine(dirPath, fileBase) : dirPath;
            else target = Path.Combine(dirPath, fileBase + Path.GetExtension(partSource));
            target = Path.GetFullPath(target);
            if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal)) { list.Add(Skip(kind, partLabel, partSource, "Zielpfad läge außerhalb der Bibliothek")); continue; }

            if (string.Equals(target, partSource, StringComparison.Ordinal))
            {
                plannedTargets.Add(target);
                list.Add(new PlanEntry(kind, partLabel, partSource, target, "unchanged", null, new(), isDisc));
                continue;
            }
            if (!plannedTargets.Add(target)) { list.Add(Skip(kind, partLabel, partSource, "Ziel wird bereits von einer anderen Datei belegt", target)); continue; }
            // Nur Groß-/Kleinschreibung anders: dasselbe Objekt auf Dateisystemen ohne Unterscheidung, kein Konflikt
            if (!string.Equals(target, partSource, StringComparison.OrdinalIgnoreCase) && (File.Exists(target) || Directory.Exists(target)))
            { list.Add(Skip(kind, partLabel, partSource, "Ziel existiert bereits", target)); continue; }

            var sidecars = new List<SidecarMove>();
            if (cfg.MoveSidecarFiles && !isDisc)
            {
                var srcDir = Path.GetDirectoryName(partSource)!;
                var srcBase = Path.GetFileNameWithoutExtension(partSource);
                foreach (var f in Directory.EnumerateFiles(srcDir))
                {
                    if (parts.Contains(f, StringComparer.Ordinal)) continue;
                    var suffix = SidecarMatcher.Suffix(srcBase, Path.GetFileName(f));
                    if (suffix is null) continue;
                    var scTarget = Path.Combine(dirPath, fileBase + suffix);
                    if (File.Exists(scTarget) || !plannedTargets.Add(scTarget)) continue;   // nichts überschreiben
                    sidecars.Add(new SidecarMove(f, scTarget));
                }
            }
            list.Add(new PlanEntry(kind, partLabel, partSource, target, "move", null, sidecars, isDisc));
        }
        return list;
    }

    /// <summary>Alle Platzhalterwerte eines Eintrags. Fehlende Pflichtwerte (Staffel/Episode) ergeben einen Überspringen-Grund.</summary>
    private Dictionary<string, object?> Values(BaseItem valueItem, BaseItem streamItem, Video? video, string used, out string? skipReason)
    {
        skipReason = null;
        bool Need(string n) => used.Contains(n, StringComparison.OrdinalIgnoreCase);
        BaseItem meta = valueItem;
        Dictionary<string, object?> v;

        if (valueItem is Episode ep)
        {
            var series = ep.Series;
            if (series is null) { skipReason = "keiner Serie zugeordnet"; return new(); }
            if (ep.IndexNumber is null || ep.ParentIndexNumber is null) { skipReason = "Staffel- oder Episodennummer fehlt in den Metadaten"; return new(); }
            meta = series;
            v = Values(series, series.Name, series.ProductionYear);
            v["showtitle"] = series.Name;
            v["season"] = ep.ParentIndexNumber.Value;
            v["seasonname"] = Need("seasonname") ? ep.Season?.Name : null;
            v["episode"] = ep.IndexNumber.Value;
            v["episodeend"] = ep.IndexNumberEnd;
            v["episodeyear"] = ep.PremiereDate?.Year;
            // Jellyfins Platzhaltername "Episode N" gilt als fehlender Episodentitel
            v["episodetitle"] = string.IsNullOrWhiteSpace(ep.Name) || ep.Name == $"Episode {ep.IndexNumber}" ? null : ep.Name;
        }
        else
        {
            v = Values(valueItem, valueItem.Name, valueItem.ProductionYear);
            v["movieset"] = (valueItem as Movie)?.TmdbCollectionName;
        }

        v["originaltitle"] = string.IsNullOrWhiteSpace(meta.OriginalTitle) ? null : meta.OriginalTitle;
        v["sorttitle"] = string.IsNullOrWhiteSpace(meta.ForcedSortName) ? null : meta.ForcedSortName;
        v["studio"] = meta.Studios is { Length: > 0 } st ? string.Join(", ", st) : null;
        if (Need("director")) v["director"] = Directors(meta);

        if (new[] { "resolution", "videocodec", "audiocodec", "channels", "audiolanguage", "subtitlelanguage" }.Any(Need))
        {
            var streams = _media.GetMediaStreams(streamItem.Id);
            var vs = streams.FirstOrDefault(s => s.Type == MediaStreamType.Video);
            var audio = streams.Where(s => s.Type == MediaStreamType.Audio).ToList();
            v["videocodec"] = vs?.Codec;
            v["resolution"] = Resolution(vs);
            v["audiocodec"] = audio.FirstOrDefault()?.Codec;
            v["channels"] = audio.FirstOrDefault()?.Channels;
            v["audiolanguage"] = Langs(audio);
            v["subtitlelanguage"] = Langs(streams.Where(s => s.Type == MediaStreamType.Subtitle));
        }
        v["bluray"] = video?.VideoType == VideoType.BluRay;
        v["dvd"] = video?.VideoType == VideoType.Dvd;
        v["3d"] = video?.Video3DFormat is not null;
        return v;
    }

    private readonly Dictionary<Guid, string?> _directors = new();

    private string? Directors(BaseItem meta)
    {
        if (_directors.TryGetValue(meta.Id, out var cached)) return cached;   // pro Serie nur einmal
        string? r = null;
        try
        {
            var d = _library.GetPeople(meta).Where(p => p.Type == PersonKind.Director).Select(p => p.Name).Distinct().ToList();
            if (d.Count > 0) r = string.Join(", ", d);
        }
        catch (Exception ex) { _log.LogDebug(ex, "MediaOrganizer: Regisseure nicht lesbar"); }
        return _directors[meta.Id] = r;
    }

    private static string? Langs(IEnumerable<MediaStream> streams)
    {
        var l = streams.Select(s => s.Language).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToList();
        return l.Count > 0 ? string.Join("-", l) : null;
    }

    /// <summary>Wie MediaElch: "1080p", "720p", bei Zeilensprung "1080i". Breite zählt mit, damit Kinoformate (1920x800) als 1080p gelten.</summary>
    internal static string? Resolution(MediaStream? s)
    {
        if (s is null) return null;
        int w = s.Width ?? 0, h = s.Height ?? 0;
        if (w == 0 && h == 0) return null;
        var r = w >= 3700 || h >= 2100 ? "2160" : w >= 2500 || h >= 1400 ? "1440" : w >= 1850 || h >= 1000 ? "1080"
              : w >= 1200 || h >= 700 ? "720" : h >= 560 ? "576" : h >= 460 ? "480" : h.ToString();
        return r + (s.IsInterlaced ? "i" : "p");
    }

    private static Dictionary<string, object?> Values(BaseItem metaSource, string? title, int? year)
    {
        metaSource.ProviderIds.TryGetValue(MetadataProvider.Imdb.ToString(), out var imdb);
        metaSource.ProviderIds.TryGetValue(MetadataProvider.Tvdb.ToString(), out var tvdb);
        metaSource.ProviderIds.TryGetValue(MetadataProvider.Tmdb.ToString(), out var tmdb);
        // Steht das Jahr schon im Titel ("Murmeltier (1993)"), nicht doppelt anhängen
        if (title is not null && year is > 0)
            title = System.Text.RegularExpressions.Regex.Replace(title, @"\s*\(" + year + @"\)\s*$", string.Empty);
        return new Dictionary<string, object?>
        {
            ["title"] = title,
            ["year"] = year is > 0 ? year : null,
            ["imdb"] = imdb,
            ["tvdb"] = tvdb,
            ["tmdb"] = tmdb,
        };
    }

    /// <summary>Vorlage ausfüllen und als Ordner- bzw. Dateiname bereinigen (ß-Option, Doppelpunkt-Ersatz, Schlusspunkte nur bei Ordnern).</summary>
    private static string Clean(string template, Dictionary<string, object?> v, PluginConfiguration cfg, bool isFile)
    {
        var rendered = TemplateEngine.Render(template, v);
        if (cfg.NormalizeDashes) rendered = rendered.Replace('–', '-').Replace('—', '-');   // Gedankenstriche aus den Metadaten ("Scrubs – Die Anfänger")
        if (cfg.ReplaceSharpS) rendered = rendered.Replace("ß", "ss").Replace("ẞ", "SS");
        var name = TemplateEngine.SanitizeSegment(rendered, cfg.ColonReplacementText, trimTrailingDots: !isFile);
        return string.IsNullOrEmpty(cfg.SpaceReplacement) ? name : name.Replace(" ", cfg.SpaceReplacement);
    }

    private static PlanEntry Skip(string kind, string label, string source, string reason, string target = "")
        => new(kind, label, source, target, "skipped", reason, new());

    /// <summary>
    /// Echtes Umbenennen von Ordnern: Gehen alle Einträge eines Serien-/Film-/Staffelordners in denselben neuen Ordner,
    /// wird der Ordner selbst umbenannt (samt Inhalt wie .actors, Bildern, nfo) statt Datei für Datei zu verschieben.
    /// Bleibt etwas übersprungen oder existiert das Ziel schon, bleibt es beim Verschieben einzelner Dateien.
    /// </summary>
    private void RenameFolders(RunResult result, List<string> roots)
    {
        for (var depth = 1; depth <= 2; depth++)
        {
            var groups = result.Entries.Select((e, i) => (e, i)).Where(x => !x.e.IsDirectory)
                .GroupBy(x => FolderKey(x.e.Source, roots, depth)).Where(g => g.Key is not null).ToList();
            foreach (var g in groups)
            {
                var oldDir = g.Key!;
                if (!g.All(x => x.e.Status == "move")) continue;
                var newKeys = g.Select(x => FolderKey(x.e.Target, roots, depth)).Distinct().ToList();
                if (newKeys.Count != 1 || newKeys[0] is null) continue;
                var newDir = newKeys[0]!;
                if (string.Equals(oldDir, newDir, StringComparison.Ordinal)) continue;
                if (!string.Equals(Path.GetDirectoryName(oldDir), Path.GetDirectoryName(newDir), StringComparison.Ordinal)) continue;
                if (!string.Equals(oldDir, newDir, StringComparison.OrdinalIgnoreCase) && (Directory.Exists(newDir) || File.Exists(newDir))) continue;
                // Liegt noch etwas anderes Geplantes (z. B. übersprungen) im Ordner? Dann nicht anfassen.
                var prefix = oldDir + Path.DirectorySeparatorChar;
                if (result.Entries.Any(x => x.Status != "move" && x.Source.StartsWith(prefix, StringComparison.Ordinal))) continue;

                var paths = new[] { oldDir, newDir };
                foreach (var p in paths) _monitor.ReportFileSystemChangeBeginning(p);
                try
                {
                    MovePath(oldDir, newDir, true);
                    string Re(string path) => path.StartsWith(prefix, StringComparison.Ordinal) ? newDir + Path.DirectorySeparatorChar + path.Substring(prefix.Length) : path;
                    foreach (var (e, i) in g)
                        result.Entries[i] = e with { Source = Re(e.Source), Sidecars = e.Sidecars.Select(sc => sc with { Source = Re(sc.Source) }).ToList() };
                }
                catch (Exception ex)
                {
                    result.Errors.Add($"{oldDir}: Ordner nicht umbenannt ({ex.Message}), einzelne Dateien werden verschoben");
                    _log.LogWarning(ex, "MediaOrganizer: Ordner {Dir} nicht umbenannt", oldDir);
                }
                finally { foreach (var p in paths) _monitor.ReportFileSystemChangeComplete(p, false); }
            }
        }
    }

    /// <summary>Die ersten <paramref name="depth"/> Ordnerebenen unterhalb des Bibliotheksordners; null, wenn die Datei nicht tief genug liegt.</summary>
    private static string? FolderKey(string path, List<string> roots, int depth)
    {
        var root = roots.Where(r => path.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.Ordinal)).OrderByDescending(r => r.Length).FirstOrDefault();
        if (root is null) return null;
        var segs = path.Substring(root.Length + 1).Split(Path.DirectorySeparatorChar);
        return segs.Length > depth ? Path.Combine(new[] { root }.Concat(segs.Take(depth)).ToArray()) : null;
    }

    private void Execute(PlanEntry e)
    {
        var paths = new[] { e.Source, e.Target };
        foreach (var p in paths) _monitor.ReportFileSystemChangeBeginning(p);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(e.Target)!);
            MovePath(e.Source, e.Target, e.IsDirectory);
            foreach (var sc in e.Sidecars)
            {
                try { MovePath(sc.Source, sc.Target, false); }
                catch (Exception ex) { _log.LogWarning(ex, "MediaOrganizer: Begleitdatei {File} nicht verschoben", sc.Source); }
            }
        }
        finally
        {
            foreach (var p in paths) _monitor.ReportFileSystemChangeComplete(p, false);
        }
    }

    /// <summary>Verschiebt Datei oder Ordner; bei reiner Änderung der Groß-/Kleinschreibung über einen Zwischennamen (wie MediaElch).</summary>
    private static void MovePath(string src, string dst, bool isDir)
    {
        void Move(string a, string b) { if (isDir) Directory.Move(a, b); else File.Move(a, b, overwrite: false); }
        if (string.Equals(src, dst, StringComparison.OrdinalIgnoreCase))
        {
            var tmp = src + ".mo_tmp";
            Move(src, tmp);
            Move(tmp, dst);
        }
        else Move(src, dst);
    }

    /// <summary>
    /// Umbenannte Ordner: übrig gebliebene Dateien (poster.jpg, tvshow.nfo, season01-poster.jpg ...) mitnehmen,
    /// sonst bleibt der alte Ordner zurück. Nie, wenn dort noch eine übersprungene Datei liegt.
    /// </summary>
    private void MoveLeftovers(List<PlanEntry> entries, List<string> roots, PluginConfiguration cfg)
    {
        var pairs = new HashSet<(string Old, string New)>();
        foreach (var e in entries.Where(e => e.Status == "move" && !e.IsDirectory))
        {
            var o = Path.GetDirectoryName(e.Source)!; var n = Path.GetDirectoryName(e.Target)!;
            for (var level = e.Kind == "Episode" ? 2 : 1; level > 0; level--)   // Episode: Staffel- und Serienordner
            {
                if (roots.Contains(o) || roots.Contains(n)) break;
                if (o != n) pairs.Add((o, n));
                o = Path.GetDirectoryName(o)!; n = Path.GetDirectoryName(n)!;
            }
        }
        var blocked = entries.Where(e => e.Status == "skipped").Select(e => e.Source).ToList();
        foreach (var (o, n) in pairs.OrderByDescending(p => p.Old.Length))
        {
            if (!Directory.Exists(o)) continue;
            var prefix = o + Path.DirectorySeparatorChar;
            if (blocked.Any(b => b.StartsWith(prefix, StringComparison.Ordinal))) continue;
            try
            {
                foreach (var f in Directory.EnumerateFiles(o).ToList())
                {
                    var t = Path.Combine(n, Path.GetFileName(f));
                    if (File.Exists(t)) continue;
                    _monitor.ReportFileSystemChangeBeginning(f);
                    try { Directory.CreateDirectory(n); File.Move(f, t, overwrite: false); }
                    finally { _monitor.ReportFileSystemChangeComplete(f, false); }
                }
                if (cfg.RemoveEmptyFolders) CleanupEmpty(o, roots);
            }
            catch (Exception ex) { _log.LogWarning(ex, "MediaOrganizer: Restdateien aus {Dir} nicht verschoben", o); }
        }
    }

    /// <summary>Löscht den Ordner und leer gewordene Elternordner, aber nie einen Bibliotheksordner.</summary>
    private static void CleanupEmpty(string dir, List<string> roots)
    {
        dir = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar);
        while (!roots.Contains(dir, StringComparer.Ordinal)
               && roots.Any(r => dir.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.Ordinal))
               && Directory.Exists(dir)
               && !Directory.EnumerateFileSystemEntries(dir).Any())
        {
            Directory.Delete(dir);
            dir = Path.GetDirectoryName(dir)!;
        }
    }
}
