using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using MacroDeckHost.Application.CompanionApp;
using MacroDeckHost.Infrastructure.CompanionApp;
using MacroDeckHost.Tests.UnitTests.Http;
using Serilog;

namespace MacroDeckHost.Tests.UnitTests.CompanionApp;

public class CompanionAppReleaseClientTests
{
	private static readonly byte[] _signingCertificate = ApkSigningCertificatesTests.Certificate(1);
	private static readonly string _pinnedCertificate = ApkSigningCertificatesTests.Hex(_signingCertificate);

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
	public async Task The_published_manifest_is_read()
	{
		var client = Client(new FakeHttpMessageHandler(Encoding.UTF8.GetBytes(Manifest())));

		var release = await client.GetLatestAsync(CancellationToken.None);

		Assert.That(release,
			Is.EqualTo(new CompanionAppRelease("26.1.0",
				9,
				new Uri("https://github.com/Lunatico0/LunaticDeck/releases/download/companion-26.1.0/companion-26.1.0.apk"),
				new string('a', 64),
				new DateTimeOffset(2026, 9, 24, 7, 22, 57, TimeSpan.Zero))));
	}

	[TestCase("http://github.com/Lunatico0/LunaticDeck/releases/download/v1/app.apk")]
	[TestCase("https://evil.example/companion/android/x.apk")]
	[TestCase("https://github.com:8443/Lunatico0/LunaticDeck/releases/download/v1/app.apk")]
	public async Task A_manifest_pointing_anywhere_but_the_release_host_over_https_is_rejected(string url)
	{
		var client = Client(new FakeHttpMessageHandler(Encoding.UTF8.GetBytes(Manifest(url))));

		Assert.That(await client.GetLatestAsync(CancellationToken.None), Is.Null);
	}

	[Test]
	public void A_release_asset_of_this_repository_is_accepted()
	{
		var url = "https://github.com/Lunatico0/LunaticDeck/releases/download/v1/app.apk";

		var release = CompanionAppReleaseClient.Validate(ManifestModel(url));

		Assert.That(release?.Url, Is.EqualTo(new Uri(url)));
	}

	[TestCase("https://packages.macro-deck.app/x.apk")]
	[TestCase("https://github.com/otro/repo/releases/download/v1/app.apk")]
	[TestCase("http://github.com/Lunatico0/LunaticDeck/releases/download/v1/app.apk")]
	[TestCase("https://github.com/Lunatico0/LunaticDeck/archive/v1/app.apk")]
	[TestCase("https://github.com/Lunatico0/LunaticDeck/releases/download/../../../otro/app.apk")]
	[TestCase("https://user@github.com/Lunatico0/LunaticDeck/releases/download/v1/app.apk")]
	[TestCase("https://release-assets.githubusercontent.com/Lunatico0/LunaticDeck/releases/download/v1/app.apk")]
	public void An_apk_url_outside_this_repository_releases_is_rejected(string url)
	{
		Assert.That(CompanionAppReleaseClient.Validate(ManifestModel(url)), Is.Null);
	}

	[Test]
	public void The_manifest_is_read_from_this_repository_releases()
	{
		Assert.That(CompanionAppReleaseClient.ManifestUrl,
			Is.EqualTo(new Uri("https://github.com/Lunatico0/LunaticDeck/releases/download/updater/companion-android-latest.json")));
	}

	[Test]
	public async Task The_manifest_is_read_through_a_redirect_to_the_release_asset_host()
	{
		var asset = new Uri("https://release-assets.githubusercontent.com/github-production-release-asset/1/manifest?sig=x");
		var handler = new RoutingHandler()
			.Redirect(CompanionAppReleaseClient.ManifestUrl, asset)
			.Ok(asset, Encoding.UTF8.GetBytes(Manifest()));

		var release = await Client(handler).GetLatestAsync(CancellationToken.None);

		Assert.That(release?.Version, Is.EqualTo("26.1.0"));
		Assert.That(handler.Requested, Is.EqualTo(new[] { CompanionAppReleaseClient.ManifestUrl, asset }));
	}

	[TestCase("https://evil.example/manifest.json")]
	[TestCase("http://release-assets.githubusercontent.com/manifest.json")]
	[TestCase("https://release-assets.githubusercontent.com:8443/manifest.json")]
	public async Task A_manifest_redirect_off_the_allowed_https_hosts_is_not_followed(string target)
	{
		var destination = new Uri(target);
		var handler = new RoutingHandler()
			.Redirect(CompanionAppReleaseClient.ManifestUrl, destination)
			.Ok(destination, Encoding.UTF8.GetBytes(Manifest()));

		var release = await Client(handler).GetLatestAsync(CancellationToken.None);

		Assert.That(release, Is.Null);
		Assert.That(handler.Requested, Is.EqualTo(new[] { CompanionAppReleaseClient.ManifestUrl }));
	}

	[Test]
	public async Task More_than_five_redirects_are_not_followed()
	{
		var handler = new RoutingHandler();
		var current = CompanionAppReleaseClient.ManifestUrl;
		for (var hop = 1; hop <= 6; hop++)
		{
			var next = new Uri($"https://objects.githubusercontent.com/hop/{hop}");
			handler.Redirect(current, next);
			current = next;
		}

		handler.Ok(current, Encoding.UTF8.GetBytes(Manifest()));

		var release = await Client(handler).GetLatestAsync(CancellationToken.None);

		Assert.That(release, Is.Null);
		Assert.That(handler.Requested, Has.Count.EqualTo(6));
		Assert.That(handler.Requested, Does.Not.Contain(current));
	}

	[Test]
	public async Task The_apk_is_downloaded_through_a_redirect_and_still_checked_against_the_manifest()
	{
		var apk = ApkSigningCertificatesTests.Apk([_signingCertificate], jarCertificates: [_signingCertificate]);
		var release = Release(apk);
		var asset = new Uri("https://release-assets.githubusercontent.com/github-production-release-asset/1/apk?sig=x");
		var handler = new RoutingHandler().Redirect(release.Url, asset).Ok(asset, apk);
		var destination = Path.Combine(_directory, "companion.apk");

		var outcome = await Client(handler).DownloadAsync(release, destination, CancellationToken.None);

		Assert.That(outcome, Is.EqualTo(CompanionApkDownloadOutcome.Downloaded));
		Assert.That(await File.ReadAllBytesAsync(destination), Is.EqualTo(apk));
		Assert.That(handler.Requested, Is.EqualTo(new[] { release.Url, asset }));
	}

	[Test]
	public async Task A_redirected_apk_that_differs_from_the_manifest_checksum_is_discarded()
	{
		var apk = ApkSigningCertificatesTests.Apk([_signingCertificate], jarCertificates: [_signingCertificate]);
		var release = Release([1, 2, 3]);
		var asset = new Uri("https://release-assets.githubusercontent.com/github-production-release-asset/1/apk?sig=x");
		var handler = new RoutingHandler().Redirect(release.Url, asset).Ok(asset, apk);

		var outcome = await Client(handler)
			.DownloadAsync(release, Path.Combine(_directory, "companion.apk"), CancellationToken.None);

		Assert.That(outcome, Is.EqualTo(CompanionApkDownloadOutcome.VerificationFailed));
		Assert.That(Directory.EnumerateFileSystemEntries(_directory), Is.Empty);
	}

	[TestCase("https://evil.example/app.apk")]
	[TestCase("http://release-assets.githubusercontent.com/app.apk")]
	public async Task An_apk_redirect_off_the_allowed_https_hosts_is_not_followed(string target)
	{
		var apk = ApkSigningCertificatesTests.Apk([_signingCertificate], jarCertificates: [_signingCertificate]);
		var release = Release(apk);
		var destination = new Uri(target);
		var handler = new RoutingHandler().Redirect(release.Url, destination).Ok(destination, apk);

		var outcome = await Client(handler)
			.DownloadAsync(release, Path.Combine(_directory, "companion.apk"), CancellationToken.None);

		Assert.That(outcome, Is.EqualTo(CompanionApkDownloadOutcome.DownloadFailed));
		Assert.That(handler.Requested, Is.EqualTo(new[] { release.Url }));
		Assert.That(Directory.EnumerateFileSystemEntries(_directory), Is.Empty);
	}

	[Test]
	public async Task A_manifest_without_a_valid_checksum_is_rejected()
	{
		var client = Client(new FakeHttpMessageHandler(Encoding.UTF8.GetBytes(Manifest(sha256: "abc"))));

		Assert.That(await client.GetLatestAsync(CancellationToken.None), Is.Null);
	}

	[Test]
	public async Task An_unreachable_manifest_yields_no_release()
	{
		var client = Client(new FakeHttpMessageHandler(status: HttpStatusCode.ServiceUnavailable));

		Assert.That(await client.GetLatestAsync(CancellationToken.None), Is.Null);
	}

	[Test]
	public async Task A_matching_apk_signed_with_the_pinned_certificate_is_kept()
	{
		var apk = ApkSigningCertificatesTests.Apk([_signingCertificate], jarCertificates: [_signingCertificate]);
		var destination = Path.Combine(_directory, "companion.apk");

		var outcome = await Client(new FakeHttpMessageHandler(apk))
			.DownloadAsync(Release(apk), destination, CancellationToken.None);

		Assert.That(outcome, Is.EqualTo(CompanionApkDownloadOutcome.Downloaded));
		Assert.That(await File.ReadAllBytesAsync(destination), Is.EqualTo(apk));
	}

	[Test]
	public async Task An_apk_that_differs_from_the_manifest_checksum_is_discarded()
	{
		var apk = ApkSigningCertificatesTests.Apk([_signingCertificate]);
		var destination = Path.Combine(_directory, "companion.apk");

		var outcome = await Client(new FakeHttpMessageHandler(apk))
			.DownloadAsync(Release([1, 2, 3]), destination, CancellationToken.None);

		Assert.That(outcome, Is.EqualTo(CompanionApkDownloadOutcome.VerificationFailed));
		Assert.That(Directory.EnumerateFileSystemEntries(_directory), Is.Empty);
	}

	[Test]
	public async Task An_apk_signed_by_another_key_is_discarded_even_when_the_manifest_vouches_for_it()
	{
		var apk = ApkSigningCertificatesTests.Apk([ApkSigningCertificatesTests.Certificate(9)]);
		var destination = Path.Combine(_directory, "companion.apk");

		var outcome = await Client(new FakeHttpMessageHandler(apk))
			.DownloadAsync(Release(apk), destination, CancellationToken.None);

		Assert.That(outcome, Is.EqualTo(CompanionApkDownloadOutcome.VerificationFailed));
		Assert.That(Directory.EnumerateFileSystemEntries(_directory), Is.Empty);
	}

	[Test]
	public async Task An_apk_whose_jar_signature_uses_another_key_is_discarded_for_android_6()
	{
		var apk = ApkSigningCertificatesTests.Apk([_signingCertificate],
			jarCertificates: [ApkSigningCertificatesTests.Certificate(9)]);

		var outcome = await Client(new FakeHttpMessageHandler(apk))
			.DownloadAsync(Release(apk), Path.Combine(_directory, "companion.apk"), CancellationToken.None);

		Assert.That(outcome, Is.EqualTo(CompanionApkDownloadOutcome.VerificationFailed));
	}

	[Test]
	public async Task An_apk_with_a_second_foreign_signer_is_discarded()
	{
		var apk = ApkSigningCertificatesTests.Apk([_signingCertificate, ApkSigningCertificatesTests.Certificate(9)]);

		var outcome = await Client(new FakeHttpMessageHandler(apk))
			.DownloadAsync(Release(apk), Path.Combine(_directory, "companion.apk"), CancellationToken.None);

		Assert.That(outcome, Is.EqualTo(CompanionApkDownloadOutcome.VerificationFailed));
	}

	[Test]
	public async Task An_oversized_download_is_refused()
	{
		var handler = new FakeHttpMessageHandler([1],
			headers:
			[
				("Content-Length", (CompanionAppReleaseClient.MaxApkBytes + 1).ToString(CultureInfo.InvariantCulture))
			]);

		var outcome = await Client(handler)
			.DownloadAsync(Release([1]), Path.Combine(_directory, "companion.apk"), CancellationToken.None);

		Assert.That(outcome, Is.EqualTo(CompanionApkDownloadOutcome.DownloadFailed));
	}

	private static CompanionAppReleaseClient Client(HttpMessageHandler handler)
	{
		return new CompanionAppReleaseClient(handler, _pinnedCertificate, new LoggerConfiguration().CreateLogger());
	}

	private static CompanionAppRelease Release(byte[] apk)
	{
		return new CompanionAppRelease("26.1.0",
			9,
			new Uri("https://github.com/Lunatico0/LunaticDeck/releases/download/companion-26.1.0/companion-26.1.0.apk"),
			Convert.ToHexStringLower(SHA256.HashData(apk)),
			null);
	}

	private static CompanionAppReleaseClient.Manifest ManifestModel(string url)
	{
		return new CompanionAppReleaseClient.Manifest
		{
			Version = "26.1.0", VersionCode = 9, Url = url, Sha256 = new string('a', 64)
		};
	}

	private static string Manifest(string? url = null, string? sha256 = null)
	{
		return $$"""
				 {
				   "version": "26.1.0",
				   "versionCode": 9,
				   "url": "{{url ?? "https://github.com/Lunatico0/LunaticDeck/releases/download/companion-26.1.0/companion-26.1.0.apk"}}",
				   "sha256": "{{sha256 ?? new string('A', 64)}}",
				   "signingCertificateSha256": "234a32a93375414d115cf41fb9e7f62d6ed2cbb882cf5b49ce3d1c4f704a27e4",
				   "publishedAt": "2026-09-24T07:22:57Z"
				 }
				 """;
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

		public RoutingHandler Ok(Uri at, byte[] body)
		{
			_routes[at] = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };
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
