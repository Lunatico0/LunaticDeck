using MacroDeckHost.Application.ScreenSavers;
using MacroDeckHost.Application.Triggers;
using MacroDeckHost.Application.Triggers.Providers;
using MacroDeckHost.Application.Ui.Sessions;
using MacroDeck.Sdk.Identity;

namespace MacroDeckHost.Application.MusicPlayer;

/// <summary>Whether anyone is consuming the music player state right now. While nobody is, the poll of the
/// players and the broadcast of their state can stop.</summary>
public interface IMusicPlayerDemand
{
	/// <summary>The last evaluated answer. True until the first evaluation says otherwise.</summary>
	bool IsDemanded { get; }

	/// <summary>Raised with the new answer each time it flips.</summary>
	event Action<bool>? Changed;

	/// <summary>Re-reads the sources and returns the answer. A client leaving raises no event, so the
	/// broadcast tick calls this to notice it.</summary>
	bool Evaluate();
}

/// <summary>Demanded when a client is awake (a client resting on the Now playing screensaver counts), or
/// when some trigger or automation listens to a music player event. Spotify variables are not a consumer
/// yet: a variable nobody else watches goes stale while every client rests.</summary>
public sealed class MusicPlayerDemand : IMusicPlayerDemand
{
	private static readonly string[] _eventIds =
	[
		MusicPlayerEventProvider.TrackChangedEventId,
		MusicPlayerEventProvider.PlaybackStartedEventId,
		MusicPlayerEventProvider.PlaybackPausedEventId,
		MusicPlayerEventProvider.PlaybackStoppedEventId,
		MusicPlayerEventProvider.DeviceChangedEventId,
		MusicPlayerEventProvider.VolumeChangedEventId,
		MusicPlayerEventProvider.PlayerConnectedEventId,
		MusicPlayerEventProvider.PlayerDisconnectedEventId
	];

	private static readonly string[] _qualifiedEventIds =
	[
		.. _eventIds.Select(id => QualifiedId.Create(MusicPlayerEventProvider.ProviderIdValue,
				id,
				OwnerIdKind.HostProvider,
				LocalIdKind.Declared,
				"Event")
			.ToString())
	];

	private readonly IUiClientActivity _clients;
	private readonly IEventSubscriptionIndex _subscriptions;
	private readonly Lock _sync = new();

	private volatile bool _demanded = true;

	public MusicPlayerDemand(IUiClientActivity clients, IEventSubscriptionIndex subscriptions)
	{
		_clients = clients;
		_subscriptions = subscriptions;
		// Both are singletons that live as long as this one, so nothing needs unsubscribing.
		_clients.MayHaveWoken += () => Evaluate();
		_subscriptions.Changed += () => Evaluate();
	}

	public bool IsDemanded => _demanded;

	public event Action<bool>? Changed;

	public bool Evaluate()
	{
		var demanded = _clients.AnyClientAwake(BuiltInScreenSavers.NowPlaying) || AnyEventListener();

		// Raised under the lock so two evaluations never deliver their flips out of order. The handlers
		// only set a flag or complete a task, and none of them evaluates again.
		lock (_sync)
		{
			if (_demanded != demanded)
			{
				_demanded = demanded;
				Changed?.Invoke(demanded);
			}
		}

		return demanded;
	}

	private bool AnyEventListener()
	{
		foreach (var id in _qualifiedEventIds)
		{
			if (_subscriptions.HasSubscribers(id))
			{
				return true;
			}
		}

		return false;
	}
}
