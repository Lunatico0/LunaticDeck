using System.Security.Cryptography;
using System.Text;

namespace MacroDeckHost.Application.Icons;

public sealed record InstalledApp(string Id, string Name, string FileName);

public interface IInstalledAppsService
{
	Task<IReadOnlyList<InstalledApp>> List(CancellationToken cancellationToken);

	// Only an id present in the current list resolves; the client never supplies a path.
	Task<string?> ResolveShortcutPath(string id, CancellationToken cancellationToken);
}

public sealed class InstalledAppsService : IInstalledAppsService
{
	private static readonly TimeSpan _cacheDuration = TimeSpan.FromSeconds(60);

	private static readonly string[] _uninstallerMarkers = ["uninstall", "desinstalar"];

	private readonly IInstalledAppScanner _scanner;
	private readonly TimeProvider _time;
	private readonly object _gate = new();
	private Task<Snapshot>? _current;

	public InstalledAppsService(IInstalledAppScanner scanner, TimeProvider time)
	{
		_scanner = scanner;
		_time = time;
	}

	public async Task<IReadOnlyList<InstalledApp>> List(CancellationToken cancellationToken)
	{
		var snapshot = await GetSnapshot().WaitAsync(cancellationToken);
		return snapshot.Apps;
	}

	public async Task<string?> ResolveShortcutPath(string id, CancellationToken cancellationToken)
	{
		var snapshot = await GetSnapshot().WaitAsync(cancellationToken);
		return snapshot.PathsById.GetValueOrDefault(id);
	}

	// No timer: the cache expires lazily on the next request, so an idle host never scans or wakes up.
	private Task<Snapshot> GetSnapshot()
	{
		lock (_gate)
		{
			var current = _current;
			if (current is not null && !IsStale(current))
			{
				return current;
			}

			// The scan is shared and must not die with the first caller's token.
			_current = Task.Run(Build);
			return _current;
		}
	}

	private bool IsStale(Task<Snapshot> task)
	{
		if (!task.IsCompleted)
		{
			return false;
		}

		return !task.IsCompletedSuccessfully || _time.GetUtcNow() - task.Result.CreatedAt >= _cacheDuration;
	}

	private Snapshot Build()
	{
		var seenTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var apps = new List<InstalledApp>();
		var paths = new Dictionary<string, string>(StringComparer.Ordinal);

		var candidates = _scanner.Scan()
			.Where(IsListable)
			.OrderBy(shortcut => NameOf(shortcut), StringComparer.OrdinalIgnoreCase)
			.ThenBy(shortcut => shortcut.ShortcutPath, StringComparer.OrdinalIgnoreCase);

		foreach (var shortcut in candidates)
		{
			if (!seenTargets.Add(shortcut.TargetPath ?? shortcut.ShortcutPath))
			{
				continue;
			}

			var id = IdOf(shortcut.ShortcutPath);
			apps.Add(new InstalledApp(id, NameOf(shortcut), FileNameOf(shortcut)));
			paths[id] = shortcut.ShortcutPath;
		}

		return new Snapshot(apps, paths, _time.GetUtcNow());
	}

	private static bool IsListable(InstalledAppShortcut shortcut)
	{
		if (shortcut.TargetPath is not null && !shortcut.TargetExists)
		{
			return false;
		}

		var name = NameOf(shortcut);
		return !_uninstallerMarkers.Any(marker => name.Contains(marker, StringComparison.OrdinalIgnoreCase));
	}

	private static string NameOf(InstalledAppShortcut shortcut)
	{
		return Path.GetFileNameWithoutExtension(shortcut.ShortcutPath);
	}

	private static string FileNameOf(InstalledAppShortcut shortcut)
	{
		return Path.GetFileName(shortcut.TargetPath ?? shortcut.ShortcutPath);
	}

	private static string IdOf(string shortcutPath)
	{
		var hash = SHA256.HashData(Encoding.UTF8.GetBytes(shortcutPath));
		return Convert.ToHexStringLower(hash)[..16];
	}

	private sealed record Snapshot(
		IReadOnlyList<InstalledApp> Apps,
		IReadOnlyDictionary<string, string> PathsById,
		DateTimeOffset CreatedAt);
}
