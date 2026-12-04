namespace MacroDeckHost.Application.PluginPackages;

public sealed class PluginPackageCatalog : IPluginPackageCatalog
{
	private static readonly TimeSpan _cacheDuration = TimeSpan.FromMinutes(10);
	private static readonly TimeSpan _unavailableCacheDuration = TimeSpan.FromMinutes(1);

	private readonly IPluginPackageReleaseClient _client;
	private readonly TimeProvider _time;
	private readonly object _gate = new();
	private Task<Snapshot>? _current;

	public PluginPackageCatalog(IPluginPackageReleaseClient client, TimeProvider time)
	{
		_client = client;
		_time = time;
	}

	public async Task<PluginPackageCatalogSnapshot> GetAsync(CancellationToken cancellationToken)
	{
		var snapshot = await GetSnapshot().WaitAsync(cancellationToken);
		return snapshot.Catalog;
	}

	public async Task<PluginPackage?> FindAsync(string id, CancellationToken cancellationToken)
	{
		var snapshot = await GetSnapshot().WaitAsync(cancellationToken);
		return snapshot.Catalog.Packages.FirstOrDefault(package => string.Equals(package.Id, id, StringComparison.Ordinal));
	}

	// No timer: the cache expires lazily on the next request, so an idle host never asks GitHub or wakes up.
	private Task<Snapshot> GetSnapshot()
	{
		lock (_gate)
		{
			var current = _current;
			if (current is not null && !IsStale(current))
			{
				return current;
			}

			// The download is shared and must not die with the first caller's token.
			_current = Task.Run(Build);
			return _current;
		}
	}

	private bool IsStale(Task<Snapshot> task)
	{
		if (!task.IsCompleted)
		{
			return false;
		}

		if (!task.IsCompletedSuccessfully)
		{
			return true;
		}

		var snapshot = task.Result;
		var duration = snapshot.Catalog.Status == PluginPackageCatalogStatus.Unavailable
			? _unavailableCacheDuration
			: _cacheDuration;
		return _time.GetUtcNow() - snapshot.CreatedAt >= duration;
	}

	private async Task<Snapshot> Build()
	{
		PluginPackageManifestResult manifest;
		try
		{
			manifest = await _client.GetManifestAsync(CancellationToken.None);
		}
		catch (Exception)
		{
			manifest = PluginPackageManifestResult.Unavailable;
		}

		return new Snapshot(ToCatalog(manifest), _time.GetUtcNow());
	}

	private static PluginPackageCatalogSnapshot ToCatalog(PluginPackageManifestResult manifest)
	{
		return manifest.Status switch
		{
			PluginPackageManifestStatus.Found when manifest.Packages.Count > 0 =>
				new PluginPackageCatalogSnapshot(PluginPackageCatalogStatus.Ok, manifest.Packages),
			PluginPackageManifestStatus.Unavailable =>
				new PluginPackageCatalogSnapshot(PluginPackageCatalogStatus.Unavailable, []),
			_ => new PluginPackageCatalogSnapshot(PluginPackageCatalogStatus.Empty, [])
		};
	}

	private sealed record Snapshot(PluginPackageCatalogSnapshot Catalog, DateTimeOffset CreatedAt);
}
