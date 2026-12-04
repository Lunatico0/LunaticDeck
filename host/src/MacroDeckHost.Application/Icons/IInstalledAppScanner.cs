namespace MacroDeckHost.Application.Icons;

// One Start menu shortcut as found on disk. TargetPath is null when the shortcut does not name a file
// (Store apps, unreadable links); TargetExists is only meaningful when TargetPath is set.
public sealed record InstalledAppShortcut(string ShortcutPath, string? TargetPath, bool TargetExists);

public interface IInstalledAppScanner
{
	IReadOnlyList<InstalledAppShortcut> Scan();
}
