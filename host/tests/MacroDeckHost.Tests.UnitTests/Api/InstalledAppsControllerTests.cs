using MacroDeckHost.Api.Controllers;
using MacroDeckHost.Application.Icons;
using MacroDeckHost.Application.Ui.Transport;
using MacroDeckHost.Application.Ui.Transport.Messages.Icons;
using MacroDeckHost.Domain.Common;
using MacroDeckHost.Domain.Enums;
using MacroDeckHost.Tests.UnitTests.Icons;
using MacroDeckHost.Tests.UnitTests.Icons.InstalledApps;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace MacroDeckHost.Tests.UnitTests.Api;

[TestFixture]
public class InstalledAppsControllerTests
{
	private sealed class RecordingImportHandler
		: IUiTransportMessageHandler<ImportSingleIconFromPathRequest, ImportSingleIconResponse>
	{
		public List<ImportSingleIconFromPathRequest> Requests { get; } = [];

		public ImportSingleIconResponse Response { get; set; } = new()
		{
			Success = true,
			Icon = new Icon { Id = "11111111-1111-1111-1111-111111111111" }
		};

		public ValueTask<ImportSingleIconResponse> Handle(
			ImportSingleIconFromPathRequest request,
			CancellationToken cancellationToken)
		{
			Requests.Add(request);
			return ValueTask.FromResult(Response);
		}
	}

	private FakeInstalledAppScanner _scanner = null!;
	private FakeAppIconExtractor _extractor = null!;
	private RecordingImportHandler _import = null!;
	private InstalledAppsService _service = null!;
	private InstalledAppIconCache _iconCache = null!;
	private InstalledAppsController _controller = null!;
	private string _spotifyId = null!;

	[SetUp]
	public async Task SetUp()
	{
		_scanner = new FakeInstalledAppScanner();
		_scanner.Shortcuts.Add(new InstalledAppShortcut(@"C:\Start\Spotify.lnk", @"C:\a\Spotify.exe", true));
		_extractor = new FakeAppIconExtractor();
		_import = new RecordingImportHandler();
		_service = new InstalledAppsService(_scanner, new ManualTimeProvider());
		_iconCache = new InstalledAppIconCache();
		_controller = CreateController();
		_spotifyId = (await _service.List(CancellationToken.None))[0].Id;
	}

	private InstalledAppsController CreateController()
	{
		return new InstalledAppsController(_service, _extractor, _iconCache, _import)
		{
			ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
		};
	}

	[Test]
	public async Task GetIcon_ExtractsEachIconOnceAndServesTheCachedCopyAfter()
	{
		_extractor.Results[@"C:\Start\Spotify.lnk"] =
			Result.Ok<ExtractedAppIcon, IconError>(new ExtractedAppIcon([1, 2, 3], "Spotify.png"));

		await _controller.GetIcon(_spotifyId, CancellationToken.None);
		var second = await CreateController().GetIcon(_spotifyId, CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(_extractor.Requested, Has.Count.EqualTo(1));
			Assert.That(((FileContentResult)second).FileContents, Is.EqualTo(new byte[] { 1, 2, 3 }));
		});
	}

	[Test]
	public async Task GetIcon_TellsTheBrowserToKeepItPrivatelyForAnHour()
	{
		_extractor.Results[@"C:\Start\Spotify.lnk"] =
			Result.Ok<ExtractedAppIcon, IconError>(new ExtractedAppIcon([1, 2, 3], "Spotify.png"));

		await _controller.GetIcon(_spotifyId, CancellationToken.None);

		Assert.That(_controller.Response.Headers.CacheControl.ToString(), Is.EqualTo("private, max-age=3600"));
	}

	[Test]
	public async Task GetIcon_DoesNotCacheAFailedExtraction()
	{
		await _controller.GetIcon(_spotifyId, CancellationToken.None);
		await _controller.GetIcon(_spotifyId, CancellationToken.None);

		Assert.That(_extractor.Requested, Has.Count.EqualTo(2));
	}

	[Test]
	public void IconCache_DropsTheLeastRecentlyUsedIconOnceFull()
	{
		var cache = new InstalledAppIconCache(capacity: 2);
		cache.Set("a", new ExtractedAppIcon([1], "a.png"));
		cache.Set("b", new ExtractedAppIcon([2], "b.png"));
		cache.TryGet("a", out _);
		cache.Set("c", new ExtractedAppIcon([3], "c.png"));

		Assert.Multiple(() =>
		{
			Assert.That(cache.Count, Is.EqualTo(2));
			Assert.That(cache.TryGet("a", out _), Is.True);
			Assert.That(cache.TryGet("b", out _), Is.False);
			Assert.That(cache.TryGet("c", out _), Is.True);
		});
	}

	[Test]
	public async Task GetAll_ReturnsTheListedApps()
	{
		var result = await _controller.GetAll(CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(result, Has.Count.EqualTo(1));
			Assert.That(result[0].Id, Is.EqualTo(_spotifyId));
			Assert.That(result[0].Name, Is.EqualTo("Spotify"));
			Assert.That(result[0].FileName, Is.EqualTo("Spotify.exe"));
		});
	}

	[Test]
	public async Task GetIcon_ServesTheExtractedPng()
	{
		_extractor.Results[@"C:\Start\Spotify.lnk"] =
			Result.Ok<ExtractedAppIcon, IconError>(new ExtractedAppIcon([1, 2, 3], "Spotify.png"));

		var result = await _controller.GetIcon(_spotifyId, CancellationToken.None);

		Assert.That(result, Is.InstanceOf<FileContentResult>());
		var file = (FileContentResult)result;
		Assert.Multiple(() =>
		{
			Assert.That(file.ContentType, Is.EqualTo("image/png"));
			Assert.That(file.FileContents, Is.EqualTo(new byte[] { 1, 2, 3 }));
		});
	}

	[Test]
	public async Task GetIcon_UnknownIdIs404AndNeverReadsAPath()
	{
		var result = await _controller.GetIcon(@"C:\Windows\notepad.exe", CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(result, Is.InstanceOf<NotFoundResult>());
			Assert.That(_extractor.Requested, Is.Empty);
		});
	}

	[Test]
	public async Task Import_UsesTheSingleFromPathHandlerWithTheDefaultPack()
	{
		var result = await _controller.Import(_spotifyId, CancellationToken.None);

		Assert.That(result, Is.InstanceOf<OkObjectResult>());
		var body = (InstalledAppImportResponse)((OkObjectResult)result).Value!;
		Assert.Multiple(() =>
		{
			Assert.That(body.IconId, Is.EqualTo("11111111-1111-1111-1111-111111111111"));
			Assert.That(_import.Requests, Has.Count.EqualTo(1));
			Assert.That(_import.Requests[0].Path, Is.EqualTo(@"C:\Start\Spotify.lnk"));
			Assert.That(_import.Requests[0].PackId, Is.Null.Or.Empty);
		});
	}

	[Test]
	public async Task Import_UnknownIdIs404AndImportsNothing()
	{
		var result = await _controller.Import("deadbeefdeadbeef", CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(result, Is.InstanceOf<NotFoundResult>());
			Assert.That(_import.Requests, Is.Empty);
		});
	}
}
