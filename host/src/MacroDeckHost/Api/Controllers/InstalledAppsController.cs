using MacroDeckHost.Application.Icons;
using MacroDeckHost.Application.Ui.Transport;
using MacroDeckHost.Application.Ui.Transport.Messages.Icons;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;

namespace MacroDeckHost.Api.Controllers;

public sealed record InstalledAppImportResponse(string IconId);

[ApiController]
[Route("api/installed-apps")]
public class InstalledAppsController : ControllerBase
{
	private static readonly FileExtensionContentTypeProvider _contentTypes = new();

	private readonly IInstalledAppsService _apps;
	private readonly IAppIconExtractor _extractor;
	private readonly InstalledAppIconCache _iconCache;

	private readonly IUiTransportMessageHandler<ImportSingleIconFromPathRequest, ImportSingleIconResponse>
		_importSingleFromPath;

	public InstalledAppsController(
		IInstalledAppsService apps,
		IAppIconExtractor extractor,
		InstalledAppIconCache iconCache,
		IUiTransportMessageHandler<ImportSingleIconFromPathRequest, ImportSingleIconResponse> importSingleFromPath)
	{
		_apps = apps;
		_extractor = extractor;
		_iconCache = iconCache;
		_importSingleFromPath = importSingleFromPath;
	}

	[HttpGet]
	public async Task<IReadOnlyList<InstalledApp>> GetAll(CancellationToken ct)
	{
		return await _apps.List(ct);
	}

	[HttpGet("{id}/icon")]
	public async Task<IActionResult> GetIcon(string id, CancellationToken ct)
	{
		var path = await _apps.ResolveShortcutPath(id, ct);
		if (path is null)
		{
			return NotFound();
		}

		if (!_iconCache.TryGet(path, out var icon))
		{
			var extracted = await _extractor.Extract(path, ct);
			if (!extracted.Success)
			{
				return NotFound();
			}

			icon = extracted.Data!;
			_iconCache.Set(path, icon);
		}

		// The picker asks for the same icons on every open: the browser keeps them for an hour, never a shared
		// cache, since the list comes from this PC.
		Response.Headers.CacheControl = "private, max-age=3600";
		if (!_contentTypes.TryGetContentType(icon.FileName, out var contentType))
		{
			contentType = "application/octet-stream";
		}

		return File(icon.Content, contentType);
	}

	[HttpPost("{id}/import")]
	public async Task<IActionResult> Import(string id, CancellationToken ct)
	{
		var path = await _apps.ResolveShortcutPath(id, ct);
		if (path is null)
		{
			return NotFound();
		}

		// Same path as POST api/icons/single-from-path with no pack id, so the default pack applies.
		var response = await _importSingleFromPath.Handle(new ImportSingleIconFromPathRequest { Path = path }, ct);
		if (!response.Success || response.Icon is null)
		{
			return BadRequest(response);
		}

		return Ok(new InstalledAppImportResponse(response.Icon.Id));
	}
}
