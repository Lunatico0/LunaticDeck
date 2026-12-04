namespace MacroDeckHost.Application.Icons;

/// <summary>
/// Keeps the icons already extracted from installed app shortcuts, so the picker does not read the same .lnk and
/// .exe again on every open. Bounded: once full, the least recently used icon is dropped. Only successful
/// extractions are kept.
/// </summary>
public sealed class InstalledAppIconCache
{
	public const int DefaultCapacity = 64;

	private readonly int _capacity;
	private readonly Dictionary<string, LinkedListNode<(string Path, ExtractedAppIcon Icon)>> _entries =
		new(StringComparer.OrdinalIgnoreCase);
	private readonly LinkedList<(string Path, ExtractedAppIcon Icon)> _recency = new();
	private readonly Lock _gate = new();

	public InstalledAppIconCache(int capacity = DefaultCapacity)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
		_capacity = capacity;
	}

	public int Count
	{
		get
		{
			lock (_gate)
			{
				return _entries.Count;
			}
		}
	}

	public bool TryGet(string shortcutPath, out ExtractedAppIcon icon)
	{
		lock (_gate)
		{
			if (_entries.TryGetValue(shortcutPath, out var node))
			{
				_recency.Remove(node);
				_recency.AddFirst(node);
				icon = node.Value.Icon;
				return true;
			}
		}

		icon = null!;
		return false;
	}

	public void Set(string shortcutPath, ExtractedAppIcon icon)
	{
		lock (_gate)
		{
			if (_entries.TryGetValue(shortcutPath, out var existing))
			{
				_recency.Remove(existing);
				_entries.Remove(shortcutPath);
			}

			_entries[shortcutPath] = _recency.AddFirst((shortcutPath, icon));

			while (_entries.Count > _capacity)
			{
				var oldest = _recency.Last!;
				_recency.RemoveLast();
				_entries.Remove(oldest.Value.Path);
			}
		}
	}
}
