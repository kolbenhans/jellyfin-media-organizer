using Jellyfin.Plugin.MediaOrganizer.Logic;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.MediaOrganizer.Api;

[ApiController]
[Authorize(Policy = "RequiresElevation")]
[Route("MediaOrganizer")]
[Produces("application/json")]
public class OrganizerController : ControllerBase
{
    private static readonly SemaphoreSlim RunLock = new(1, 1);
    private readonly ILibraryManager _library;
    private readonly ILibraryMonitor _monitor;
    private readonly IMediaSourceManager _media;
    private readonly ITaskManager _tasks;
    private readonly ILoggerFactory _loggers;

    public OrganizerController(ILibraryManager library, ILibraryMonitor monitor, IMediaSourceManager media, ITaskManager tasks, ILoggerFactory loggers)
    {
        _library = library;
        _monitor = monitor;
        _media = media;
        _tasks = tasks;
        _loggers = loggers;
    }

    /// <summary>Bibliotheken zur Auswahl auf der Konfigurationsseite.</summary>
    [HttpGet("Libraries")]
    public ActionResult<IEnumerable<object>> Libraries()
        => Ok(_library.GetVirtualFolders().Select(f => new { f.ItemId, f.Name, CollectionType = f.CollectionType?.ToString() }));

    /// <summary>Laufende Server-Aufgaben (Bibliotheksscan, Trickplay ...). Während eines Scans stimmen die Pfade in der Datenbank evtl. noch nicht.</summary>
    [HttpGet("Status")]
    public ActionResult<object> Status()
    {
        var running = _tasks.ScheduledTasks
            .Where(t => t.State != TaskState.Idle)
            .Select(t => new { t.Name, Key = t.ScheduledTask.Key, Progress = t.CurrentProgress, State = t.State.ToString() })
            .ToList();
        return Ok(new { Busy = running.Any(t => t.Key == LibraryScanKey), Tasks = running });
    }

    private const string LibraryScanKey = "RefreshLibrary";

    private bool LibraryScanRunning()
        => _tasks.ScheduledTasks.Any(t => t.State == TaskState.Running && t.ScheduledTask.Key == LibraryScanKey);

    /// <summary>Vorschau (dryRun=true) oder echtes Umbenennen/Verschieben (dryRun=false).</summary>
    [HttpPost("Run")]
    public async Task<ActionResult<RunResult>> Run([FromQuery] string? libraryId, [FromQuery] bool dryRun = true, [FromQuery] bool force = false)
    {
        var cfg = Plugin.Instance?.Configuration;
        if (cfg is null) return Problem("Plugin nicht geladen.");

        if (!dryRun && !force && LibraryScanRunning())
            return Conflict("Die Bibliothek wird gerade gescannt. Erst abwarten oder bewusst fortfahren.");

        if (!await RunLock.WaitAsync(0))
            return Conflict("Es läuft bereits ein Durchgang.");
        try
        {
            var svc = new OrganizerService(_library, _monitor, _media, _loggers.CreateLogger<OrganizerService>());
            return await Task.Run(() => svc.Run(libraryId, dryRun, cfg));
        }
        finally
        {
            RunLock.Release();
        }
    }
}
