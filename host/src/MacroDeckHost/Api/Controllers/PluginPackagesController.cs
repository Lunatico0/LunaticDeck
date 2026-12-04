using MacroDeck.Plugin.Packaging.Artifacts;
using MacroDeck.Plugin.Packaging.Manifest;
using MacroDeckHost.Api.Support;
using MacroDeckHost.Application.Persistence.Repositories;
using MacroDeckHost.Application.PluginPackages;
using MacroDeckHost.Application.Plugins.Installation;
using MacroDeckHost.Application.Plugins.Runtime;
using Microsoft.AspNetCore.Mvc;

namespace MacroDeckHost.Api.Controllers;

public sealed record PluginPackageBody(
	string Id,
	string Name,
	string Description,
	IReadOnlyList<string> Includes,
	string Version);

public sealed record GetPluginPackagesResponse(string Status, IReadOnlyList<PluginPackageBody> Packages);

public sealed record PluginPackageInstallErrorBody(string Error);

[ApiController]
[Route("api/plugin-packages")]
public class PluginPackagesController : ControllerBase
{
	private const string TempFolderName = "lunaticdeck-plugin-packages";

	private readonly IPluginPackageCatalog _packages;
	private readonly IPluginPackageReleaseClient _releases;
	private readonly IPluginInstaller _installer;
	private readonly IPluginInstallationCatalog _installationCatalog;
	private readonly IPluginManifestReader _manifestReader;
	private readonly IPluginArtifactCache _cache;
	private readonly IPluginTrustRecordRepository _trustRecords;

	public PluginPackagesController(
		IPluginPackageCatalog packages,
		IPluginPackageReleaseClient releases,
		IPluginInstaller installer,
		IPluginInstallationCatalog installationCatalog,
		IPluginManifestReader manifestReader,
		IPluginArtifactCache cache,
		IPluginTrustRecordRepository trustRecords)
	{
		_packages = packages;
		_releases = releases;
		_installer = installer;
		_installationCatalog = installationCatalog;
		_manifestReader = manifestReader;
		_cache = cache;
		_trustRecords = trustRecords;
	}

	[HttpGet]
	public async Task<GetPluginPackagesResponse> GetAll(CancellationToken ct)
	{
		var snapshot = await _packages.GetAsync(ct);
		var status = snapshot.Status switch
		{
			PluginPackageCatalogStatus.Ok => "ok",
			PluginPackageCatalogStatus.Empty => "empty",
			_ => "unavailable"
		};
		return new GetPluginPackagesResponse(status,
			snapshot.Packages
				.Select(package => new PluginPackageBody(package.Id,
					package.Name,
					package.Description,
					package.Includes,
					package.Version))
				.ToList());
	}

	[HttpPost("{id}/install")]
	public async Task<IActionResult> Install(string id, CancellationToken ct)
	{
		// Same refusal install-path gives, checked before anything is downloaded.
		var refusal = PortabilityHttp.RefuseUnlessDesktop(HttpContext);
		if (refusal is not null)
		{
			return Ok(new PluginInstallActionResponse(false, null, null, null, false, false, [], refusal));
		}

		var package = await _packages.FindAsync(id, ct);
		if (package is null)
		{
			return NotFound();
		}

		// The installer only accepts a local path with the .macroDeckPlugin extension.
		var directory = Path.Combine(Path.GetTempPath(), TempFolderName, Guid.NewGuid().ToString("N"));
		var path = Path.Combine(directory, package.Id + ".macroDeckPlugin");
		try
		{
			Directory.CreateDirectory(directory);
			var outcome = await _releases.DownloadAsync(package, path, ct);
			switch (outcome)
			{
				case PluginPackageDownloadOutcome.ChecksumMismatch:
					return BadRequest(new PluginPackageInstallErrorBody("checksum"));
				case PluginPackageDownloadOutcome.DownloadFailed:
					return BadRequest(new PluginPackageInstallErrorBody("download"));
			}

			// The same handler as install-path, so its signature and trust checks apply unchanged.
			var installPath = new PluginInstallationController(_installer,
				_installationCatalog,
				_manifestReader,
				_cache,
				_trustRecords) { ControllerContext = ControllerContext };
			return Ok(await installPath.InstallFromPath(new InstallPluginPathRequest { Path = path }, ct));
		}
		finally
		{
			TryDeleteDirectory(directory);
		}
	}

	private static void TryDeleteDirectory(string directory)
	{
		try
		{
			if (Directory.Exists(directory))
			{
				Directory.Delete(directory, true);
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}
}
