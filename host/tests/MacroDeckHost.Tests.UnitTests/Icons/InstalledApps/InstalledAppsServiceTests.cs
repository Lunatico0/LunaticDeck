using MacroDeckHost.Application.Icons;

namespace MacroDeckHost.Tests.UnitTests.Icons.InstalledApps;

[TestFixture]
public class InstalledAppsServiceTests
{
	private FakeInstalledAppScanner _scanner = null!;
	private ManualTimeProvider _time = null!;
	private InstalledAppsService _service = null!;

	[SetUp]
	public void SetUp()
	{
		_scanner = new FakeInstalledAppScanner();
		_time = new ManualTimeProvider();
		_service = new InstalledAppsService(_scanner, _time);
	}

	private static InstalledAppShortcut Shortcut(
		string name,
		string? target = null,
		bool targetExists = true,
		string folder = @"C:\Start")
	{
		return new InstalledAppShortcut($@"{folder}\{name}.lnk", target, targetExists);
	}

	[Test]
	public async Task List_OrdersByNameIgnoringCase()
	{
		_scanner.Shortcuts.AddRange([
			Shortcut("zoom", @"C:\a\Zoom.exe"),
			Shortcut("Spotify", @"C:\a\Spotify.exe"),
			Shortcut("alpha", @"C:\a\Alpha.exe")
		]);

		var apps = await _service.List(CancellationToken.None);

		Assert.That(apps.Select(app => app.Name), Is.EqualTo(new[] { "alpha", "Spotify", "zoom" }));
	}

	[Test]
	public async Task List_UsesTheTargetFileNameOrTheShortcutNameWhenUnresolved()
	{
		_scanner.Shortcuts.AddRange([
			Shortcut("Spotify", @"C:\a\Spotify.exe"),
			Shortcut("Store App")
		]);

		var apps = await _service.List(CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(apps.Single(app => app.Name == "Spotify").FileName, Is.EqualTo("Spotify.exe"));
			Assert.That(apps.Single(app => app.Name == "Store App").FileName, Is.EqualTo("Store App.lnk"));
		});
	}

	[Test]
	public async Task List_KeepsOneEntryPerTargetIgnoringCase()
	{
		_scanner.Shortcuts.AddRange([
			Shortcut("Spotify", @"C:\a\Spotify.exe", folder: @"C:\Start\Music"),
			Shortcut("Spotify", @"c:\A\SPOTIFY.exe", folder: @"C:\Start")
		]);

		var apps = await _service.List(CancellationToken.None);

		Assert.That(apps, Has.Count.EqualTo(1));
	}

	[Test]
	public async Task List_ExcludesUninstallersAndMissingTargets()
	{
		_scanner.Shortcuts.AddRange([
			Shortcut("Spotify", @"C:\a\Spotify.exe"),
			Shortcut("Uninstall Spotify", @"C:\a\unins000.exe"),
			Shortcut("Desinstalar Zoom", @"C:\a\Zoom-un.exe"),
			Shortcut("Gone", @"C:\a\Gone.exe", false)
		]);

		var apps = await _service.List(CancellationToken.None);

		Assert.That(apps.Select(app => app.Name), Is.EqualTo(new[] { "Spotify" }));
	}

	[Test]
	public async Task Id_IsStableAcrossListsAndDiffersPerShortcut()
	{
		_scanner.Shortcuts.AddRange([
			Shortcut("Spotify", @"C:\a\Spotify.exe"),
			Shortcut("Zoom", @"C:\a\Zoom.exe")
		]);

		var first = await _service.List(CancellationToken.None);
		_time.Advance(TimeSpan.FromMinutes(5));
		var second = await _service.List(CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(second.Select(app => app.Id), Is.EqualTo(first.Select(app => app.Id)));
			Assert.That(first[0].Id, Is.Not.EqualTo(first[1].Id));
			Assert.That(first[0].Id, Does.Match("^[0-9a-f]{16}$"));
		});
	}

	[Test]
	public async Task ResolveShortcutPath_ReturnsThePathOfAListedIdOnly()
	{
		_scanner.Shortcuts.Add(Shortcut("Spotify", @"C:\a\Spotify.exe"));
		var apps = await _service.List(CancellationToken.None);

		var listed = await _service.ResolveShortcutPath(apps[0].Id, CancellationToken.None);
		var unknown = await _service.ResolveShortcutPath("deadbeefdeadbeef", CancellationToken.None);
		var rawPath = await _service.ResolveShortcutPath(@"C:\Windows\notepad.exe", CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(listed, Is.EqualTo(@"C:\Start\Spotify.lnk"));
			Assert.That(unknown, Is.Null);
			Assert.That(rawPath, Is.Null);
		});
	}

	[Test]
	public async Task List_ScansOnceWithinTheCacheWindowAndAgainAfterIt()
	{
		_scanner.Shortcuts.Add(Shortcut("Spotify", @"C:\a\Spotify.exe"));

		await _service.List(CancellationToken.None);
		_time.Advance(TimeSpan.FromSeconds(59));
		await _service.List(CancellationToken.None);
		Assert.That(_scanner.ScanCount, Is.EqualTo(1));

		_time.Advance(TimeSpan.FromSeconds(2));
		await _service.List(CancellationToken.None);
		Assert.That(_scanner.ScanCount, Is.EqualTo(2));
	}

	[Test]
	public async Task List_ConcurrentCallersShareOneScan()
	{
		_scanner.Shortcuts.Add(Shortcut("Spotify", @"C:\a\Spotify.exe"));
		_scanner.Gate = new TaskCompletionSource();

		var first = _service.List(CancellationToken.None);
		var second = _service.List(CancellationToken.None);
		_scanner.Gate.SetResult();
		await Task.WhenAll(first, second);

		Assert.That(_scanner.ScanCount, Is.EqualTo(1));
	}
}
