using MacroDeckHost.Application.Icons;
using MacroDeckHost.Platform.ShellLinks;
using ILogger = Serilog.ILogger;

namespace MacroDeckHost.Infrastructure.Icons.AppIcons;

// Reads the .lnk files under the Start menu (all users and current user). Windows only: elsewhere the
// default roots are empty, so the list is empty.
public sealed class StartMenuInstalledAppScanner : IInstalledAppScanner
{
	private static readonly EnumerationOptions _options = new()
	{
		RecurseSubdirectories = true,
		IgnoreInaccessible = true,
		AttributesToSkip = FileAttributes.System
	};

	private readonly ILogger _logger;
	private readonly IReadOnlyList<string> _roots;

	public StartMenuInstalledAppScanner(ILogger logger)
		: this(logger, DefaultRoots())
	{
	}

	public StartMenuInstalledAppScanner(ILogger logger, IReadOnlyList<string> roots)
	{
		_logger = logger;
		_roots = roots;
	}

	public IReadOnlyList<InstalledAppShortcut> Scan()
	{
		var shortcuts = new List<InstalledAppShortcut>();
		foreach (var root in _roots)
		{
			if (!Directory.Exists(root))
			{
				continue;
			}

			try
			{
				foreach (var path in Directory.EnumerateFiles(root, "*.lnk", _options))
				{
					shortcuts.Add(Read(path));
				}
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				_logger.Debug(ex, "Could not enumerate the shortcuts under {Root}", root);
			}
		}

		return shortcuts;
	}

	private InstalledAppShortcut Read(string path)
	{
		try
		{
			var target = WindowsShellLinkParser.TryParseFile(path)?.TargetPath;
			if (string.IsNullOrWhiteSpace(target))
			{
				return new InstalledAppShortcut(path, null, false);
			}

			target = Environment.ExpandEnvironmentVariables(target);
			return new InstalledAppShortcut(path, target, File.Exists(target));
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
		{
			_logger.Debug(ex, "Could not read the shortcut {Path}", path);
			return new InstalledAppShortcut(path, null, false);
		}
	}

	private static List<string> DefaultRoots()
	{
		if (!OperatingSystem.IsWindows())
		{
			return [];
		}

		return new[]
			{
				Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
				Environment.GetFolderPath(Environment.SpecialFolder.Programs)
			}
			.Where(root => !string.IsNullOrEmpty(root))
			.ToList();
	}
}
