namespace MacroDeckHost.Application.PluginPackages;

public enum PluginPackageCatalogStatus
{
	Ok,
	Empty,
	Unavailable
}

public sealed record PluginPackageCatalogSnapshot(
	PluginPackageCatalogStatus Status,
	IReadOnlyList<PluginPackage> Packages);

public interface IPluginPackageCatalog
{
	Task<PluginPackageCatalogSnapshot> GetAsync(CancellationToken cancellationToken);

	// Only an id present in the current catalog resolves.
	Task<PluginPackage?> FindAsync(string id, CancellationToken cancellationToken);
}
