using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using MacroDeckHost.Application.PluginPackages;
using MacroDeckHost.Infrastructure.PluginPackages;
using Serilog;

namespace MacroDeckHost.Tests.UnitTests.PluginPackages;

public class PluginPackageReleaseClientTests
{
	private static readonly Uri _assetRedirect =
		new("https://release-assets.githubusercontent.com/github-production-release-asset/1/zip?sig=x");

	private string _directory = null!;

	[SetUp]
	public void SetUp()
	{
		_directory = Path.Combine(Path.GetTempPath(), "macro-deck-tests", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_directory);
	}

	[TearDown]
	public void TearDown()
	{
		Directory.Delete(_directory, true);
	}

	[Test]
	public void The_manifest_is_read_from_the_plugins_release_of_this_repository()
	{
		Assert.That(PluginPackageReleaseClient.ManifestUrl,
			Is.EqualTo(new Uri("https://github.com/Lunatico0/LunaticDeck/releases/download/plugins/plugin-packages.json")));
	}

	[Test]
	public void An_asset_is_downloaded_from_the_plugins_release_of_this_repository()
	{
		Assert.That(PluginPackageReleaseClient.AssetUrl("lunatic-plugins-streaming-1.0.0.zip"),
			Is.EqualTo(new Uri(
				"https://github.com/Lunatico0/LunaticDeck/releases/download/plugins/lunatic-plugins-streaming-1.0.0.zip")));
	}

	[Test]
	public async Task A_published_manifest_is_read()
	{
		var handler = new RoutingHandler().Ok(PluginPackageReleaseClient.ManifestUrl, Manifest(Entry()));

		var result = await Client(handler).GetManifestAsync(CancellationToken.None);

		Assert.That(result.Status, Is.EqualTo(PluginPackageManifestStatus.Found));
		var package = result.Packages.Single();
		Assert.Multiple(() =>
		{
			Assert.That(package.Id, Is.EqualTo("streaming"));
			Assert.That(package.Name, Is.EqualTo("Streaming"));
			Assert.That(package.Description, Is.EqualTo("OBS and Twitch"));
			Assert.That(package.Includes, Is.EqualTo(new[] { "Obs", "Twitch" }));
			Assert.That(package.Version, Is.EqualTo("1.0.0"));
			Assert.That(package.Asset, Is.EqualTo("lunatic-plugins-streaming-1.0.0.zip"));
			Assert.That(package.Sha256, Is.EqualTo(new string('a', 64)));
		});
	}

	[Test]
	public async Task A_missing_manifest_is_not_found()
	{
		var handler = new RoutingHandler();

		var result = await Client(handler).GetManifestAsync(CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(result.Status, Is.EqualTo(PluginPackageManifestStatus.NotFound));
			Assert.That(result.Packages, Is.Empty);
		});
	}

	[Test]
	public async Task A_network_failure_is_unavailable()
	{
		var handler = new RoutingHandler().Throw(PluginPackageReleaseClient.ManifestUrl);

		var result = await Client(handler).GetManifestAsync(CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(result.Status, Is.EqualTo(PluginPackageManifestStatus.Unavailable));
			Assert.That(result.Packages, Is.Empty);
		});
	}

	[Test]
	public async Task A_server_error_is_unavailable()
	{
		var handler = new RoutingHandler().Status(PluginPackageReleaseClient.ManifestUrl,
			HttpStatusCode.ServiceUnavailable);

		var result = await Client(handler).GetManifestAsync(CancellationToken.None);

		Assert.That(result.Status, Is.EqualTo(PluginPackageManifestStatus.Unavailable));
	}

	[TestCase("{ not json")]
	[TestCase("[]")]
	[TestCase("{}")]
	public async Task An_invalid_manifest_is_unavailable(string body)
	{
		var handler = new RoutingHandler().Ok(PluginPackageReleaseClient.ManifestUrl, Encoding.UTF8.GetBytes(body));

		var result = await Client(handler).GetManifestAsync(CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(result.Status, Is.EqualTo(PluginPackageManifestStatus.Unavailable));
			Assert.That(result.Packages, Is.Empty);
		});
	}

	[TestCase("../x.zip")]
	[TestCase("..")]
	[TestCase("plugins/x.zip")]
	[TestCase("plugins\\\\x.zip")]
	[TestCase("")]
	public async Task A_package_with_an_asset_that_is_not_a_plain_file_name_is_dropped(string asset)
	{
		var handler = new RoutingHandler().Ok(PluginPackageReleaseClient.ManifestUrl,
			Manifest(Entry(), Entry(id: "audio", asset: asset)));

		var result = await Client(handler).GetManifestAsync(CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(result.Status, Is.EqualTo(PluginPackageManifestStatus.Found));
			Assert.That(result.Packages.Select(package => package.Id), Is.EqualTo(new[] { "streaming" }));
		});
	}

	[TestCase("Streaming")]
	[TestCase("red y pcs")]
	[TestCase("../audio")]
	[TestCase("")]
	[TestCase("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
	public async Task A_package_with_an_invalid_id_is_dropped(string id)
	{
		var handler = new RoutingHandler().Ok(PluginPackageReleaseClient.ManifestUrl,
			Manifest(Entry(), Entry(id: id, asset: "other.zip")));

		var result = await Client(handler).GetManifestAsync(CancellationToken.None);

		Assert.That(result.Packages.Select(package => package.Id), Is.EqualTo(new[] { "streaming" }));
	}

	[Test]
	public async Task A_package_without_a_valid_checksum_is_dropped()
	{
		var handler = new RoutingHandler().Ok(PluginPackageReleaseClient.ManifestUrl,
			Manifest(Entry(), Entry(id: "audio", asset: "audio.zip", sha256: "abc")));

		var result = await Client(handler).GetManifestAsync(CancellationToken.None);

		Assert.That(result.Packages.Select(package => package.Id), Is.EqualTo(new[] { "streaming" }));
	}

	[Test]
	public async Task The_manifest_is_read_through_a_redirect_to_the_release_asset_host()
	{
		var handler = new RoutingHandler()
			.Redirect(PluginPackageReleaseClient.ManifestUrl, _assetRedirect)
			.Ok(_assetRedirect, Manifest(Entry()));

		var result = await Client(handler).GetManifestAsync(CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(result.Status, Is.EqualTo(PluginPackageManifestStatus.Found));
			Assert.That(handler.Requested, Is.EqualTo(new[] { PluginPackageReleaseClient.ManifestUrl, _assetRedirect }));
		});
	}

	[TestCase("https://evil.example/plugin-packages.json")]
	[TestCase("http://release-assets.githubusercontent.com/plugin-packages.json")]
	public async Task A_manifest_redirect_off_the_allowed_https_hosts_is_not_followed(string target)
	{
		var destination = new Uri(target);
		var handler = new RoutingHandler()
			.Redirect(PluginPackageReleaseClient.ManifestUrl, destination)
			.Ok(destination, Manifest(Entry()));

		var result = await Client(handler).GetManifestAsync(CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(result.Status, Is.EqualTo(PluginPackageManifestStatus.Unavailable));
			Assert.That(handler.Requested, Is.EqualTo(new[] { PluginPackageReleaseClient.ManifestUrl }));
		});
	}

	[Test]
	public async Task A_matching_asset_is_downloaded_through_a_redirect()
	{
		byte[] bytes = [1, 2, 3, 4];
		var package = Package(bytes);
		var handler = new RoutingHandler()
			.Redirect(PluginPackageReleaseClient.AssetUrl(package.Asset), _assetRedirect)
			.Ok(_assetRedirect, bytes);
		var destination = Path.Combine(_directory, "package.macroDeckPlugin");

		var outcome = await Client(handler).DownloadAsync(package, destination, CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(outcome, Is.EqualTo(PluginPackageDownloadOutcome.Downloaded));
			Assert.That(File.ReadAllBytes(destination), Is.EqualTo(bytes));
		});
	}

	[Test]
	public async Task An_asset_that_differs_from_the_manifest_checksum_is_discarded()
	{
		var package = Package([9, 9, 9]);
		var handler = new RoutingHandler().Ok(PluginPackageReleaseClient.AssetUrl(package.Asset), [1, 2, 3]);

		var outcome = await Client(handler)
			.DownloadAsync(package, Path.Combine(_directory, "package.macroDeckPlugin"), CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(outcome, Is.EqualTo(PluginPackageDownloadOutcome.ChecksumMismatch));
			Assert.That(Directory.EnumerateFileSystemEntries(_directory), Is.Empty);
		});
	}

	[TestCase("https://evil.example/x.zip")]
	[TestCase("http://release-assets.githubusercontent.com/x.zip")]
	[TestCase("https://release-assets.githubusercontent.com:8443/x.zip")]
	public async Task An_asset_redirect_off_the_allowed_https_hosts_is_not_followed(string target)
	{
		byte[] bytes = [1, 2, 3];
		var package = Package(bytes);
		var destination = new Uri(target);
		var handler = new RoutingHandler()
			.Redirect(PluginPackageReleaseClient.AssetUrl(package.Asset), destination)
			.Ok(destination, bytes);

		var outcome = await Client(handler)
			.DownloadAsync(package, Path.Combine(_directory, "package.macroDeckPlugin"), CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(outcome, Is.EqualTo(PluginPackageDownloadOutcome.DownloadFailed));
			Assert.That(handler.Requested, Is.EqualTo(new[] { PluginPackageReleaseClient.AssetUrl(package.Asset) }));
			Assert.That(Directory.EnumerateFileSystemEntries(_directory), Is.Empty);
		});
	}

	[Test]
	public async Task An_oversized_asset_is_refused()
	{
		byte[] bytes = [1];
		var package = Package(bytes);
		var handler = new RoutingHandler().Ok(PluginPackageReleaseClient.AssetUrl(package.Asset),
			bytes,
			(PluginPackageReleaseClient.MaxPackageBytes + 1).ToString(CultureInfo.InvariantCulture));

		var outcome = await Client(handler)
			.DownloadAsync(package, Path.Combine(_directory, "package.macroDeckPlugin"), CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(outcome, Is.EqualTo(PluginPackageDownloadOutcome.DownloadFailed));
			Assert.That(Directory.EnumerateFileSystemEntries(_directory), Is.Empty);
		});
	}

	[Test]
	public async Task A_failed_asset_download_leaves_nothing_behind()
	{
		var package = Package([1]);
		var handler = new RoutingHandler().Throw(PluginPackageReleaseClient.AssetUrl(package.Asset));

		var outcome = await Client(handler)
			.DownloadAsync(package, Path.Combine(_directory, "package.macroDeckPlugin"), CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(outcome, Is.EqualTo(PluginPackageDownloadOutcome.DownloadFailed));
			Assert.That(Directory.EnumerateFileSystemEntries(_directory), Is.Empty);
		});
	}

	private static PluginPackageReleaseClient Client(HttpMessageHandler handler)
	{
		return new PluginPackageReleaseClient(handler, new LoggerConfiguration().CreateLogger());
	}

	private static PluginPackage Package(byte[] bytes)
	{
		return new PluginPackage("streaming",
			"Streaming",
			"",
			[],
			"1.0.0",
			"lunatic-plugins-streaming-1.0.0.zip",
			Convert.ToHexStringLower(SHA256.HashData(bytes)));
	}

	private static string Entry(
		string id = "streaming",
		string asset = "lunatic-plugins-streaming-1.0.0.zip",
		string? sha256 = null)
	{
		return $$"""
				 {
				   "id": "{{id}}",
				   "name": "Streaming",
				   "description": "OBS and Twitch",
				   "includes": ["Obs", "Twitch"],
				   "version": "1.0.0",
				   "asset": "{{asset}}",
				   "sha256": "{{sha256 ?? new string('A', 64)}}"
				 }
				 """;
	}

	private static byte[] Manifest(params string[] entries)
	{
		return Encoding.UTF8.GetBytes($$"""{ "packages": [ {{string.Join(",", entries)}} ] }""");
	}

	private sealed class RoutingHandler : HttpMessageHandler
	{
		private readonly Dictionary<Uri, Func<HttpResponseMessage>> _routes = [];

		public List<Uri> Requested { get; } = [];

		public RoutingHandler Redirect(Uri from, Uri to)
		{
			_routes[from] = () =>
			{
				var response = new HttpResponseMessage(HttpStatusCode.Found);
				response.Headers.Location = to;
				return response;
			};
			return this;
		}

		public RoutingHandler Ok(Uri at, byte[] body, string? contentLength = null)
		{
			_routes[at] = () =>
			{
				var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };
				if (contentLength is not null)
				{
					response.Content.Headers.Remove("Content-Length");
					response.Content.Headers.TryAddWithoutValidation("Content-Length", contentLength);
				}

				return response;
			};
			return this;
		}

		public RoutingHandler Status(Uri at, HttpStatusCode status)
		{
			_routes[at] = () => new HttpResponseMessage(status);
			return this;
		}

		public RoutingHandler Throw(Uri at)
		{
			_routes[at] = () => throw new HttpRequestException("network down");
			return this;
		}

		protected override Task<HttpResponseMessage> SendAsync(
			HttpRequestMessage request,
			CancellationToken cancellationToken)
		{
			Requested.Add(request.RequestUri!);
			return Task.FromResult(_routes.TryGetValue(request.RequestUri!, out var route)
				? route()
				: new HttpResponseMessage(HttpStatusCode.NotFound));
		}
	}
}
