using System.Net;
using MacroDeck.Plugin.Packaging.Artifacts;
using MacroDeck.Plugin.Packaging.Manifest;
using MacroDeckHost.Api.Controllers;
using MacroDeckHost.Application.Configuration;
using MacroDeckHost.Application.PluginPackages;
using MacroDeckHost.Application.Plugins.Installation;
using MacroDeckHost.Tests.UnitTests.Auth;
using MacroDeckHost.Tests.UnitTests.PluginPackages;
using MacroDeckHost.Tests.UnitTests.Plugins.Installation;
using MacroDeckHost.Tests.UnitTests.TestSupport;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace MacroDeckHost.Tests.UnitTests.Api;

[TestFixture]
[NonParallelizable]
public class PluginPackagesControllerTests
{
	private sealed class RecordingInstaller : IPluginInstaller
	{
		public List<(PluginArtifactSource Source, PluginInstallRequest Request, bool FileExisted, byte[]? Bytes)>
			Installs { get; } = [];

		public PluginInstallResult Result { get; set; } = PluginInstallResult.Ok("com.lunatic.streaming", "1.0.0", null, true);

		public Task<PluginInstallResult> Inspect(
			PluginArtifactSource source,
			CancellationToken cancellationToken = default)
		{
			throw new NotSupportedException();
		}

		public Task<PluginInstallResult> Install(
			PluginArtifactSource source,
			PluginInstallRequest request,
			CancellationToken cancellationToken = default)
		{
			var exists = source.Path is not null && File.Exists(source.Path);
			Installs.Add((source, request, exists, exists ? File.ReadAllBytes(source.Path!) : null));
			return Task.FromResult(Result);
		}

		public Task<PluginInstallResult> Activate(
			string pluginId,
			string version,
			CancellationToken cancellationToken = default)
		{
			throw new NotSupportedException();
		}

		public Task<PluginInstallResult> Uninstall(
			string pluginId,
			PluginUninstallRequest request,
			CancellationToken cancellationToken = default)
		{
			throw new NotSupportedException();
		}
	}

	private FakePluginPackageReleaseClient _client = null!;
	private RecordingInstaller _installer = null!;
	private PluginPackagesController _controller = null!;

	[SetUp]
	public void SetUp()
	{
		_client = new FakePluginPackageReleaseClient
		{
			Manifest = FakePluginPackageReleaseClient.Found(FakePluginPackageReleaseClient.Package())
		};
		_installer = new RecordingInstaller();
		_controller = new PluginPackagesController(new PluginPackageCatalog(_client, new ManualTimeProvider()),
			_client,
			_installer,
			new FakeInstallationCatalog(),
			new PluginManifestReader(),
			new FakeArtifactCache(),
			new InMemoryPluginTrustRecordRepository())
		{
			ControllerContext = new ControllerContext { HttpContext = DesktopContext() }
		};
	}

	[Test]
	public async Task GetAll_lists_the_packages_without_their_asset_or_checksum()
	{
		var response = await _controller.GetAll(CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(response.Status, Is.EqualTo("ok"));
			Assert.That(response.Packages,
				Is.EqualTo(new[]
				{
					new PluginPackageBody("streaming", "Streaming", "OBS and Twitch", response.Packages[0].Includes, "1.0.0")
				}));
			Assert.That(response.Packages[0].Includes, Is.EqualTo(new[] { "Obs", "Twitch" }));
		});
	}

	[Test]
	public async Task GetAll_with_no_published_manifest_is_empty()
	{
		_client.Manifest = PluginPackageManifestResult.NotFound;

		var response = await _controller.GetAll(CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(response.Status, Is.EqualTo("empty"));
			Assert.That(response.Packages, Is.Empty);
		});
	}

	[Test]
	public async Task GetAll_with_github_unreachable_is_unavailable()
	{
		_client.ManifestThrows = new HttpRequestException("down");

		var response = await _controller.GetAll(CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(response.Status, Is.EqualTo("unavailable"));
			Assert.That(response.Packages, Is.Empty);
		});
	}

	[Test]
	public async Task Install_of_an_unknown_id_is_404_and_downloads_nothing()
	{
		var result = await _controller.Install("audio", CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(result, Is.InstanceOf<NotFoundResult>());
			Assert.That(_client.Downloads, Is.Empty);
			Assert.That(_installer.Installs, Is.Empty);
		});
	}

	[Test]
	public async Task Install_with_a_checksum_mismatch_is_400_and_never_installs()
	{
		_client.DownloadOutcome = PluginPackageDownloadOutcome.ChecksumMismatch;

		var result = await _controller.Install("streaming", CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(result, Is.InstanceOf<BadRequestObjectResult>());
			Assert.That(((BadRequestObjectResult)result).Value, Is.EqualTo(new PluginPackageInstallErrorBody("checksum")));
			Assert.That(_installer.Installs, Is.Empty);
			Assert.That(TempDirectoryOf(_client.Downloads.Single().Path), Does.Not.Exist);
		});
	}

	[Test]
	public async Task Install_with_a_failed_download_is_400_and_never_installs()
	{
		_client.DownloadOutcome = PluginPackageDownloadOutcome.DownloadFailed;

		var result = await _controller.Install("streaming", CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(result, Is.InstanceOf<BadRequestObjectResult>());
			Assert.That(((BadRequestObjectResult)result).Value, Is.EqualTo(new PluginPackageInstallErrorBody("download")));
			Assert.That(_installer.Installs, Is.Empty);
		});
	}

	[Test]
	public async Task Install_hands_the_downloaded_file_to_the_install_path_flow_and_deletes_it()
	{
		_client.AssetBytes = [7, 8, 9];

		var result = await _controller.Install("streaming", CancellationToken.None);

		Assert.That(result, Is.InstanceOf<OkObjectResult>());
		var response = (PluginInstallActionResponse)((OkObjectResult)result).Value!;
		var install = _installer.Installs.Single();
		Assert.Multiple(() =>
		{
			Assert.That(response.Success, Is.True);
			Assert.That(response.PluginId, Is.EqualTo("com.lunatic.streaming"));
			Assert.That(response.Activated, Is.True);
			Assert.That(install.Source.Kind, Is.EqualTo(PluginArtifactSourceKind.LocalPath));
			Assert.That(install.Source.Path, Is.EqualTo(_client.Downloads.Single().Path));
			Assert.That(install.Source.Path, Does.EndWith(".macroDeckPlugin"));
			Assert.That(install.FileExisted, Is.True);
			Assert.That(install.Bytes, Is.EqualTo(new byte[] { 7, 8, 9 }));
			Assert.That(install.Request.Force, Is.False);
			Assert.That(install.Request.AllowUnsigned, Is.False);
			Assert.That(install.Source.Path, Does.Not.Exist);
			Assert.That(TempDirectoryOf(install.Source.Path!), Does.Not.Exist);
		});
	}

	[Test]
	public async Task Install_returns_the_install_path_failure_as_is()
	{
		_installer.Result = PluginInstallResult.Fail(PluginInstallError.SignatureUntrusted, "untrusted");

		var result = await _controller.Install("streaming", CancellationToken.None);

		var response = (PluginInstallActionResponse)((OkObjectResult)result).Value!;
		Assert.Multiple(() =>
		{
			Assert.That(response.Success, Is.False);
			Assert.That(response.Error?.Code, Is.EqualTo("signature_untrusted"));
			Assert.That(_installer.Installs.Single().Source.Path, Does.Not.Exist);
		});
	}

	[Test]
	public async Task Install_from_outside_the_desktop_is_refused_like_install_path_without_downloading()
	{
		_controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };

		var result = await _controller.Install("streaming", CancellationToken.None);

		var response = (PluginInstallActionResponse)((OkObjectResult)result).Value!;
		Assert.Multiple(() =>
		{
			Assert.That(response.Success, Is.False);
			Assert.That(response.Error?.Code, Is.EqualTo("DesktopOnly"));
			Assert.That(_client.Downloads, Is.Empty);
			Assert.That(_installer.Installs, Is.Empty);
		});
	}

	private static string TempDirectoryOf(string path)
	{
		return Path.GetDirectoryName(path)!;
	}

	private static DefaultHttpContext DesktopContext()
	{
		var context = new DefaultHttpContext
		{
			Connection = { LocalPort = TestListenerPorts.Loopback, RemoteIpAddress = IPAddress.Loopback },
			Request = { Host = new HostString("127.0.0.1", TestListenerPorts.Loopback) }
		};
		context.Request.Headers[LoopbackSecret.HeaderName] = TestListenerPorts.LoopbackSecret;
		return context;
	}
}
