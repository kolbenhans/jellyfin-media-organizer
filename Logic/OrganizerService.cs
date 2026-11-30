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

public sealed record PlanEntry(string Kind, string Item, string Source, string Target, string Status, string? Reason, List<SidecarMove> Sidecars);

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
    private readonly ILogger _log;

    public OrganizerService(ILibraryManager library, ILibraryMonitor monitor, ILogger log)
    {
        _library = library;
        _monitor = monitor;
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
            var entry = Plan(item, roots, cfg, seenSources, plannedTargets);
            if (entry is null) continue;
            result.Entries.Add(entry);
            switch (entry.Status)
            {
                case "move": break;
                case "unchanged": result.Unchanged++; break;
                default: result.Skipped++; break;
            }
        }

        if (!dryRun)
        {
            var moved = new List<(PlanEntry Entry, string Root)>();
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

    private PlanEntry? Plan(BaseItem item, List<string> roots, PluginConfiguration cfg, HashSet<string> seenSources, HashSet<string> plannedTargets)
    {
        var source = item.Path;
        var kind = item is Episode ? "Episode" : "Film";
        var label = item is Episode ep0 ? $"{ep0.SeriesName} S{ep0.ParentIndexNumber:00}E{ep0.IndexNumber:00}" : item.Name;

        if (string.IsNullOrWhiteSpace(source)) return null;
        if (!seenSources.Add(source)) return null;   // gleiche Datei nur einmal planen
        if (!File.Exists(source)) return Skip(kind, label, source, "keine einzelne Videodatei (Ordner/Disc-Struktur oder Datei fehlt)");

        // Mehrteilige Filme (-part1/-part2) und Versionen (z. B. 1080p/4K) hängen an Dateinamen: nicht anfassen
        if (item is Video video && (video.AdditionalParts.Length > 0 || video.LocalAlternateVersions.Length > 0 || video.PrimaryVersionId.HasValue))
            return Skip(kind, label, source, "mehrteilig oder mit mehreren Versionen, bitte von Hand umbenennen");

        var root = roots.Where(r => source.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                        .OrderByDescending(r => r.Length).FirstOrDefault();
        if (root is null) return Skip(kind, label, source, "liegt in keinem Bibliotheksordner");

        string folderPath;
        string fileBase;

        if (item is Episode ep)
        {
            var series = ep.Series;
            if (series is null) return Skip(kind, label, source, "keiner Serie zugeordnet");
            if (ep.IndexNumber is null || ep.ParentIndexNumber is null) return Skip(kind, label, source, "Staffel- oder Episodennummer fehlt in den Metadaten");

            var v = Values(series, series.Name, series.ProductionYear);
            v["season"] = ep.ParentIndexNumber.Value;
            v["episode"] = ep.IndexNumber.Value;
            v["episodeend"] = ep.IndexNumberEnd;
            // Jellyfins Platzhaltername "Episode N" gilt als fehlender Episodentitel
            v["episodetitle"] = string.IsNullOrWhiteSpace(ep.Name) || ep.Name == $"Episode {ep.IndexNumber}" ? null : ep.Name;

            var seriesDir = Clean(cfg.SeriesFolderTemplate, v, cfg, false);
            var seasonDir = Clean(cfg.SeasonFolderTemplate, v, cfg, false);
            fileBase = Clean(cfg.EpisodeFileTemplate, v, cfg, true);
            if (seriesDir.Length == 0 || seasonDir.Length == 0 || fileBase.Length == 0) return Skip(kind, label, source, "Vorlage ergibt einen leeren Namen");
            folderPath = Path.Combine(root, seriesDir, seasonDir);
        }
        else
        {
            var v = Values(item, item.Name, item.ProductionYear);
            var movieDir = Clean(cfg.MovieFolderTemplate, v, cfg, false);
            fileBase = Clean(cfg.MovieFileTemplate, v, cfg, true);
            if (movieDir.Length == 0 || fileBase.Length == 0) return Skip(kind, label, source, "Vorlage ergibt einen leeren Namen");
            folderPath = Path.Combine(root, movieDir);
        }

        var target = Path.GetFullPath(Path.Combine(folderPath, fileBase + Path.GetExtension(source)));
        if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal)) return Skip(kind, label, source, "Zielpfad läge außerhalb der Bibliothek");

        if (string.Equals(target, source, StringComparison.Ordinal))
        {
            plannedTargets.Add(target);
            return new PlanEntry(kind, label, source, target, "unchanged", null, new());
        }
        if (!plannedTargets.Add(target)) return Skip(kind, label, source, "Zieldatei wird bereits von einer anderen Datei belegt", target);
        if (File.Exists(target) || Directory.Exists(target)) return Skip(kind, label, source, "Zieldatei existiert bereits", target);

        var sidecars = new List<SidecarMove>();
        if (cfg.MoveSidecarFiles)
        {
            var srcDir = Path.GetDirectoryName(source)!;
            var srcBase = Path.GetFileNameWithoutExtension(source);
            foreach (var f in Directory.EnumerateFiles(srcDir))
            {
                if (string.Equals(f, source, StringComparison.Ordinal)) continue;
                var suffix = SidecarMatcher.Suffix(srcBase, Path.GetFileName(f));
                if (suffix is null) continue;
                var scTarget = Path.Combine(folderPath, fileBase + suffix);
                if (File.Exists(scTarget) || !plannedTargets.Add(scTarget)) continue;   // nichts überschreiben
                sidecars.Add(new SidecarMove(f, scTarget));
            }
        }

        return new PlanEntry(kind, label, source, target, "move", null, sidecars);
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
        if (cfg.ReplaceSharpS) rendered = rendered.Replace("ß", "ss").Replace("ẞ", "SS");
        return TemplateEngine.SanitizeSegment(rendered, cfg.ColonReplacementText, trimTrailingDots: !isFile);
    }

    private static PlanEntry Skip(string kind, string label, string source, string reason, string target = "")
        => new(kind, label, source, target, "skipped", reason, new());

    private void Execute(PlanEntry e)
    {
        var targetDir = Path.GetDirectoryName(e.Target)!;
        var paths = new[] { e.Source, e.Target };
        foreach (var p in paths) _monitor.ReportFileSystemChangeBeginning(p);
        try
        {
            Directory.CreateDirectory(targetDir);
            File.Move(e.Source, e.Target, overwrite: false);
            foreach (var sc in e.Sidecars)
            {
                try { File.Move(sc.Source, sc.Target, overwrite: false); }
                catch (Exception ex) { _log.LogWarning(ex, "MediaOrganizer: Begleitdatei {File} nicht verschoben", sc.Source); }
            }
        }
        finally
        {
            foreach (var p in paths) _monitor.ReportFileSystemChangeComplete(p, false);
        }
    }

    /// <summary>
    /// Umbenannte Ordner: übrig gebliebene Dateien (poster.jpg, tvshow.nfo, season01-poster.jpg ...) mitnehmen,
    /// sonst bleibt der alte Ordner zurück. Nie, wenn dort noch eine übersprungene Datei liegt.
    /// </summary>
    private void MoveLeftovers(List<PlanEntry> entries, List<string> roots, PluginConfiguration cfg)
    {
        var pairs = new HashSet<(string Old, string New)>();
        foreach (var e in entries.Where(e => e.Status == "move"))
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
