namespace MacroDeckHost.Application.PluginPackages;

public sealed record PluginPackage(
	string Id,
	string Name,
	string Description,
	IReadOnlyList<string> Includes,
	string Version,
	string Asset,
	string Sha256);

public enum PluginPackageManifestStatus
{
	Found,
	NotFound,
	Unavailable
}

public sealed record PluginPackageManifestResult(
	PluginPackageManifestStatus Status,
	IReadOnlyList<PluginPackage> Packages)
{
	public static PluginPackageManifestResult NotFound { get; } = new(PluginPackageManifestStatus.NotFound, []);

	public static PluginPackageManifestResult Unavailable { get; } = new(PluginPackageManifestStatus.Unavailable, []);
}

public enum PluginPackageDownloadOutcome
{
	Downloaded,
	DownloadFailed,
	ChecksumMismatch
}

public interface IPluginPackageReleaseClient
{
	// Never throws for a network, HTTP or JSON problem: those come back as Unavailable.
	Task<PluginPackageManifestResult> GetManifestAsync(CancellationToken cancellationToken);

	// Writes the asset to destinationPath only when its SHA-256 matches the manifest; otherwise nothing is left there.
	Task<PluginPackageDownloadOutcome> DownloadAsync(
		PluginPackage package,
		string destinationPath,
		CancellationToken cancellationToken);
}
