using MacroDeckHost.Application.PluginPackages;

namespace MacroDeckHost.Tests.UnitTests.PluginPackages;

internal sealed class FakePluginPackageReleaseClient : IPluginPackageReleaseClient
{
	private int _manifestCount;

	public PluginPackageManifestResult Manifest { get; set; } = PluginPackageManifestResult.NotFound;

	public Exception? ManifestThrows { get; set; }

	public TaskCompletionSource? Gate { get; set; }

	public int ManifestCount => Volatile.Read(ref _manifestCount);

	public byte[] AssetBytes { get; set; } = [1, 2, 3];

	public PluginPackageDownloadOutcome DownloadOutcome { get; set; } = PluginPackageDownloadOutcome.Downloaded;

	public List<(PluginPackage Package, string Path)> Downloads { get; } = [];

	public async Task<PluginPackageManifestResult> GetManifestAsync(CancellationToken cancellationToken)
	{
		Interlocked.Increment(ref _manifestCount);
		if (Gate is { } gate)
		{
			await gate.Task;
		}

		if (ManifestThrows is { } exception)
		{
			throw exception;
		}

		return Manifest;
	}

	public async Task<PluginPackageDownloadOutcome> DownloadAsync(
		PluginPackage package,
		string destinationPath,
		CancellationToken cancellationToken)
	{
		Downloads.Add((package, destinationPath));
		if (DownloadOutcome == PluginPackageDownloadOutcome.Downloaded)
		{
			await File.WriteAllBytesAsync(destinationPath, AssetBytes, cancellationToken);
		}

		return DownloadOutcome;
	}

	public static PluginPackage Package(string id = "streaming")
	{
		return new PluginPackage(id,
			"Streaming",
			"OBS and Twitch",
			["Obs", "Twitch"],
			"1.0.0",
			$"lunatic-plugins-{id}-1.0.0.zip",
			new string('a', 64));
	}

	public static PluginPackageManifestResult Found(params PluginPackage[] packages)
	{
		return new PluginPackageManifestResult(PluginPackageManifestStatus.Found, packages);
	}
}
