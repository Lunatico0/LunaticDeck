using MacroDeckHost.Application.Icons;
using MacroDeckHost.Infrastructure.Icons.AppIcons;
using Serilog;

namespace MacroDeckHost.Tests.UnitTests.Icons.InstalledApps;

[TestFixture]
public class StartMenuInstalledAppScannerTests
{
	private string _root = null!;

	[SetUp]
	public void SetUp()
	{
		_root = Path.Combine(Path.GetTempPath(), "macro-deck-tests", Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path.Combine(_root, "Sub"));
	}

	[TearDown]
	public void TearDown()
	{
		Directory.Delete(_root, true);
	}

	[Test]
	public void Scan_FindsShortcutsRecursivelyAndSkipsOtherFiles()
	{
		File.WriteAllText(Path.Combine(_root, "Top.lnk"), "not a real link");
		File.WriteAllText(Path.Combine(_root, "Sub", "Nested.LNK"), "not a real link");
		File.WriteAllText(Path.Combine(_root, "readme.txt"), "x");
		var scanner = new StartMenuInstalledAppScanner(new LoggerConfiguration().CreateLogger(),
			[_root, Path.Combine(_root, "missing")]);

		var shortcuts = scanner.Scan();

		Assert.Multiple(() =>
		{
			Assert.That(shortcuts.Select(s => Path.GetFileName(s.ShortcutPath)),
				Is.EquivalentTo(new[] { "Top.lnk", "Nested.LNK" }));
			Assert.That(shortcuts, Is.All.Matches<InstalledAppShortcut>(s => s.TargetPath is null));
		});
	}
}
