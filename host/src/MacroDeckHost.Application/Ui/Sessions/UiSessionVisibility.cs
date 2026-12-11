using MacroDeck.Ui.Model.Surfaces;

namespace MacroDeckHost.Application.Ui.Sessions;

/// <summary>Whether a UI session is on screen on some client that is not resting on its screensaver.</summary>
public interface IUiSessionVisibility
{
	/// <summary>True when the session has at least one attached connection without an open screensaver
	/// session. No attachments, or an unknown session, is not visible.</summary>
	bool IsVisible(string sessionId);

	/// <summary>Calls <paramref name="callback" /> each time a screensaver session of the clients showing
	/// <paramref name="sessionId" /> ends. Disposing the result stops it.</summary>
	IDisposable SubscribeRestEnded(string sessionId, Action callback);

	/// <summary>Calls <paramref name="callback" /> each time a connection attaches to <paramref name="sessionId" />.
	/// Disposing the result stops it.</summary>
	IDisposable SubscribeAttached(string sessionId, Action callback);
}

/// <summary>Whether any client at all is awake, for work that serves clients in general rather than one
/// session (the music player poll).</summary>
public interface IUiClientActivity
{
	/// <summary>True when some attached connection is not resting. A connection resting on the screensaver
	/// named <paramref name="awakeScreenSaverId" /> still counts: that screensaver consumes the data.</summary>
	bool AnyClientAwake(string? awakeScreenSaverId = null);

	/// <summary>Raised when a client may have become awake: a connection attached, or a screensaver ended.
	/// A client leaving raises nothing, so a poller re-checks <see cref="AnyClientAwake" /> on its own tick
	/// to notice that.</summary>
	event Action? MayHaveWoken;
}

public sealed class UiSessionVisibility : IUiSessionVisibility, IUiClientActivity
{
	private readonly UiSessionRegistry _registry;

	public UiSessionVisibility(UiSessionRegistry registry)
	{
		_registry = registry;
		// The registry is a singleton that lives as long as this one, so nothing needs unsubscribing.
		_registry.Attached += _ => MayHaveWoken?.Invoke();
		_registry.Ended += (_, args) =>
		{
			if (args.Session.Surface.Kind == UiSurfaceKinds.ScreenSaver)
			{
				MayHaveWoken?.Invoke();
			}
		};
	}

	public event Action? MayHaveWoken;

	public bool AnyClientAwake(string? awakeScreenSaverId = null)
	{
		foreach (var connection in _registry.AttachedConnectionIds())
		{
			if (!IsResting(connection) || RestsOn(connection, awakeScreenSaverId))
			{
				return true;
			}
		}

		return false;
	}

	public bool IsVisible(string sessionId)
	{
		var session = _registry.Find(sessionId);

		if (session is null)
		{
			return false;
		}

		foreach (var connection in session.Attachments)
		{
			if (!IsResting(connection))
			{
				return true;
			}
		}

		return false;
	}

	public IDisposable SubscribeRestEnded(string sessionId, Action callback)
	{
		ArgumentNullException.ThrowIfNull(callback);

		void OnEnded(object? sender, UiSessionEndedEventArgs args)
		{
			var ended = args.Session;

			if (ended.Surface.Kind != UiSurfaceKinds.ScreenSaver)
			{
				return;
			}

			var session = _registry.Find(sessionId);

			if (session is null)
			{
				return;
			}

			// A drained screensaver ends with no attachments left, so its owner device also counts.
			if (ended.Attachments.Any(session.Attachments.Contains)
			    || string.Equals(ended.OwnerPrincipal, session.OwnerPrincipal, StringComparison.Ordinal))
			{
				callback();
			}
		}

		_registry.Ended += OnEnded;

		return new Unsubscriber(() => _registry.Ended -= OnEnded);
	}

	public IDisposable SubscribeAttached(string sessionId, Action callback)
	{
		ArgumentNullException.ThrowIfNull(callback);

		void OnAttached(string attachedSessionId)
		{
			if (string.Equals(attachedSessionId, sessionId, StringComparison.Ordinal))
			{
				callback();
			}
		}

		_registry.Attached += OnAttached;

		return new Unsubscriber(() => _registry.Attached -= OnAttached);
	}

	private bool IsResting(string connectionId)
	{
		foreach (var id in _registry.SessionIdsFor(connectionId))
		{
			var other = _registry.Find(id);

			if (other is not null
			    && other.Surface.Kind == UiSurfaceKinds.ScreenSaver
			    && other.State is not (UiSessionState.Closed or UiSessionState.Invalidated))
			{
				return true;
			}
		}

		return false;
	}

	private bool RestsOn(string connectionId, string? screenSaverId)
	{
		if (screenSaverId is null)
		{
			return false;
		}

		foreach (var id in _registry.SessionIdsFor(connectionId))
		{
			var other = _registry.Find(id);

			if (other is not null
			    && other.Surface.Kind == UiSurfaceKinds.ScreenSaver
			    && other.State is not (UiSessionState.Closed or UiSessionState.Invalidated)
			    && other.Surface.Attributes.TryGetValue(UiScreenSaverSurfaceAttributes.ScreenSaverId, out var value)
			    && value.ValueKind == System.Text.Json.JsonValueKind.String
			    && string.Equals(value.GetString(), screenSaverId, StringComparison.Ordinal))
			{
				return true;
			}
		}

		return false;
	}

	private sealed class Unsubscriber(Action dispose) : IDisposable
	{
		private Action? _dispose = dispose;

		public void Dispose()
		{
			Interlocked.Exchange(ref _dispose, null)?.Invoke();
		}
	}
}
