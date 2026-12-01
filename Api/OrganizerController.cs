using Jellyfin.Plugin.MediaOrganizer.Logic;
using MediaBrowser.Controller.Library;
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
    private readonly ILoggerFactory _loggers;

    public OrganizerController(ILibraryManager library, ILibraryMonitor monitor, IMediaSourceManager media, ILoggerFactory loggers)
    {
        _library = library;
        _monitor = monitor;
        _media = media;
        _loggers = loggers;
    }

    /// <summary>Bibliotheken zur Auswahl auf der Konfigurationsseite.</summary>
    [HttpGet("Libraries")]
    public ActionResult<IEnumerable<object>> Libraries()
        => Ok(_library.GetVirtualFolders().Select(f => new { f.ItemId, f.Name, CollectionType = f.CollectionType?.ToString() }));

    /// <summary>Vorschau (dryRun=true) oder echtes Umbenennen/Verschieben (dryRun=false).</summary>
    [HttpPost("Run")]
    public async Task<ActionResult<RunResult>> Run([FromQuery] string? libraryId, [FromQuery] bool dryRun = true)
    {
        var cfg = Plugin.Instance?.Configuration;
        if (cfg is null) return Problem("Plugin nicht geladen.");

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
