using System.Collections.Concurrent;
using MacroDeckHost.Application.Rendering;

namespace MacroDeckHost.Application.Actions;

/// <summary>
/// Which widgets have an action run in flight right now, so a key can show that it is running. A run is
/// counted from the moment the coordinator accepts it until it ends, inline or detached.
/// </summary>
public interface IWidgetRunRegistry
{
	bool IsRunning(Guid widgetId);

	void RunStarted(Guid widgetId);

	void RunEnded(Guid widgetId);
}

/// <summary>
/// Counts runs per widget and raises <see cref="IWidgetRenderSignals.RaiseRunningChanged" /> only on the
/// first run starting and the last run ending, so overlapping runs never flicker the key.
/// </summary>
public sealed class WidgetRunRegistry : IWidgetRunRegistry
{
	private readonly ConcurrentDictionary<string, int> _runs = new(StringComparer.Ordinal);
	private readonly IWidgetRenderSignals _signals;

	public WidgetRunRegistry(IWidgetRenderSignals signals)
	{
		_signals = signals;
	}

	public bool IsRunning(Guid widgetId)
	{
		return _runs.ContainsKey(widgetId.ToString());
	}

	public void RunStarted(Guid widgetId)
	{
		if (_runs.AddOrUpdate(widgetId.ToString(), 1, static (_, count) => count + 1) == 1)
		{
			_signals.RaiseRunningChanged(widgetId, true);
		}
	}

	public void RunEnded(Guid widgetId)
	{
		var key = widgetId.ToString();

		while (_runs.TryGetValue(key, out var count))
		{
			if (count <= 1)
			{
				if (_runs.TryRemove(new KeyValuePair<string, int>(key, count)))
				{
					_signals.RaiseRunningChanged(widgetId, false);
					return;
				}
			}
			else if (_runs.TryUpdate(key, count - 1, count))
			{
				return;
			}
		}
	}
}
