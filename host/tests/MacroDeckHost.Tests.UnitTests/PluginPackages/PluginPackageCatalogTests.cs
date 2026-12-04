using MacroDeckHost.Application.PluginPackages;
using MacroDeckHost.Tests.UnitTests.Auth;

namespace MacroDeckHost.Tests.UnitTests.PluginPackages;

[TestFixture]
public class PluginPackageCatalogTests
{
	private FakePluginPackageReleaseClient _client = null!;
	private ManualTimeProvider _time = null!;
	private PluginPackageCatalog _catalog = null!;

	[SetUp]
	public void SetUp()
	{
		_client = new FakePluginPackageReleaseClient();
		_time = new ManualTimeProvider();
		_catalog = new PluginPackageCatalog(_client, _time);
	}

	[Test]
	public async Task A_missing_manifest_is_an_empty_catalog()
	{
		_client.Manifest = PluginPackageManifestResult.NotFound;

		var snapshot = await _catalog.GetAsync(CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(snapshot.Status, Is.EqualTo(PluginPackageCatalogStatus.Empty));
			Assert.That(snapshot.Packages, Is.Empty);
		});
	}

	[Test]
	public async Task A_manifest_without_packages_is_an_empty_catalog()
	{
		_client.Manifest = FakePluginPackageReleaseClient.Found();

		var snapshot = await _catalog.GetAsync(CancellationToken.None);

		Assert.That(snapshot.Status, Is.EqualTo(PluginPackageCatalogStatus.Empty));
	}

	[Test]
	public async Task A_manifest_with_packages_is_ok()
	{
		_client.Manifest = FakePluginPackageReleaseClient.Found(FakePluginPackageReleaseClient.Package());

		var snapshot = await _catalog.GetAsync(CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(snapshot.Status, Is.EqualTo(PluginPackageCatalogStatus.Ok));
			Assert.That(snapshot.Packages.Select(package => package.Id), Is.EqualTo(new[] { "streaming" }));
		});
	}

	[Test]
	public async Task An_unavailable_manifest_is_an_unavailable_catalog_with_no_packages()
	{
		_client.Manifest = PluginPackageManifestResult.Unavailable;

		var snapshot = await _catalog.GetAsync(CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(snapshot.Status, Is.EqualTo(PluginPackageCatalogStatus.Unavailable));
			Assert.That(snapshot.Packages, Is.Empty);
		});
	}

	[Test]
	public async Task A_client_that_throws_is_an_unavailable_catalog()
	{
		_client.ManifestThrows = new HttpRequestException("down");

		var snapshot = await _catalog.GetAsync(CancellationToken.None);

		Assert.That(snapshot.Status, Is.EqualTo(PluginPackageCatalogStatus.Unavailable));
	}

	[Test]
	public async Task Two_reads_in_a_row_download_the_manifest_once()
	{
		_client.Manifest = FakePluginPackageReleaseClient.Found(FakePluginPackageReleaseClient.Package());

		await _catalog.GetAsync(CancellationToken.None);
		await _catalog.GetAsync(CancellationToken.None);

		Assert.That(_client.ManifestCount, Is.EqualTo(1));
	}

	[Test]
	public async Task The_manifest_is_cached_for_ten_minutes()
	{
		_client.Manifest = FakePluginPackageReleaseClient.Found(FakePluginPackageReleaseClient.Package());

		await _catalog.GetAsync(CancellationToken.None);
		_time.Advance(TimeSpan.FromMinutes(9) + TimeSpan.FromSeconds(59));
		await _catalog.GetAsync(CancellationToken.None);
		Assert.That(_client.ManifestCount, Is.EqualTo(1));

		_time.Advance(TimeSpan.FromSeconds(2));
		await _catalog.GetAsync(CancellationToken.None);
		Assert.That(_client.ManifestCount, Is.EqualTo(2));
	}

	[Test]
	public async Task An_unavailable_result_is_cached_for_one_minute()
	{
		_client.Manifest = PluginPackageManifestResult.Unavailable;

		await _catalog.GetAsync(CancellationToken.None);
		_time.Advance(TimeSpan.FromSeconds(59));
		await _catalog.GetAsync(CancellationToken.None);
		Assert.That(_client.ManifestCount, Is.EqualTo(1));

		_time.Advance(TimeSpan.FromSeconds(2));
		await _catalog.GetAsync(CancellationToken.None);
		Assert.That(_client.ManifestCount, Is.EqualTo(2));
	}

	[Test]
	public async Task Simultaneous_reads_share_one_download()
	{
		_client.Manifest = FakePluginPackageReleaseClient.Found(FakePluginPackageReleaseClient.Package());
		_client.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		var first = _catalog.GetAsync(CancellationToken.None);
		var second = _catalog.GetAsync(CancellationToken.None);
		var third = _catalog.FindAsync("streaming", CancellationToken.None);
		_client.Gate.SetResult();
		await Task.WhenAll(first, second, third);

		Assert.That(_client.ManifestCount, Is.EqualTo(1));
	}

	[Test]
	public async Task Find_resolves_only_a_listed_id()
	{
		_client.Manifest = FakePluginPackageReleaseClient.Found(FakePluginPackageReleaseClient.Package());

		var listed = await _catalog.FindAsync("streaming", CancellationToken.None);
		var unknown = await _catalog.FindAsync("audio", CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(listed?.Id, Is.EqualTo("streaming"));
			Assert.That(unknown, Is.Null);
		});
	}

	[Test]
	public void Nothing_is_requested_until_the_catalog_is_read()
	{
		Assert.That(_client.ManifestCount, Is.EqualTo(0));
	}
}
