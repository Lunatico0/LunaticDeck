using MacroDeckHost.Application.Icons;

namespace MacroDeckHost.Tests.UnitTests.Icons.InstalledApps;

internal sealed class FakeInstalledAppScanner : IInstalledAppScanner
{
	private int _scanCount;

	public List<InstalledAppShortcut> Shortcuts { get; } = [];

	public int ScanCount => _scanCount;

	// Lets a test hold the scan open to prove concurrent callers share one enumeration.
	public TaskCompletionSource? Gate { get; set; }

	public IReadOnlyList<InstalledAppShortcut> Scan()
	{
		Interlocked.Increment(ref _scanCount);
		Gate?.Task.Wait();
		return Shortcuts.ToList();
	}
}

internal sealed class ManualTimeProvider : TimeProvider
{
	private DateTimeOffset _now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

	public override DateTimeOffset GetUtcNow()
	{
		return _now;
	}

	public void Advance(TimeSpan by)
	{
		_now += by;
	}
}
