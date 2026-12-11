using MacroDeck.Sdk.Identity;
using MacroDeckHost.Application.MusicPlayer;
using MacroDeckHost.Application.ScreenSavers;
using MacroDeckHost.Application.Triggers;
using MacroDeckHost.Application.Triggers.Providers;
using MacroDeckHost.Application.Ui.Sessions;

namespace MacroDeckHost.Tests.UnitTests.MusicPlayer;

[TestFixture]
public class MusicPlayerDemandTests
{
	private FakeClients _clients = null!;
	private FakeSubscriptions _subscriptions = null!;
	private MusicPlayerDemand _demand = null!;
	private List<bool> _flips = null!;

	[SetUp]
	public void SetUp()
	{
		_clients = new FakeClients();
		_subscriptions = new FakeSubscriptions();
		_demand = new MusicPlayerDemand(_clients, _subscriptions);
		_flips = [];
		_demand.Changed += _flips.Add;
	}

	[Test]
	public void It_starts_demanded_so_an_unwired_host_keeps_polling()
	{
		Assert.That(_demand.IsDemanded, Is.True);
	}

	[Test]
	public void With_no_client_awake_and_no_listener_it_is_not_demanded_and_flips_once()
	{
		Assert.Multiple(() =>
		{
			Assert.That(_demand.Evaluate(), Is.False);
			Assert.That(_demand.Evaluate(), Is.False);
			Assert.That(_flips, Is.EqualTo(new[] { false }));
		});
	}

	[Test]
	public void An_awake_client_demands_it_and_the_screensaver_asked_about_is_now_playing()
	{
		_demand.Evaluate();
		_clients.Awake = true;

		Assert.Multiple(() =>
		{
			Assert.That(_demand.Evaluate(), Is.True);
			Assert.That(_flips, Is.EqualTo(new[] { false, true }));
			Assert.That(_clients.AskedScreenSaver, Is.EqualTo(BuiltInScreenSavers.NowPlaying));
		});
	}

	[TestCase(MusicPlayerEventProvider.TrackChangedEventId)]
	[TestCase(MusicPlayerEventProvider.PlaybackPausedEventId)]
	[TestCase(MusicPlayerEventProvider.PlayerDisconnectedEventId)]
	public void A_trigger_listening_to_a_music_event_keeps_it_demanded_with_every_client_resting(string eventId)
	{
		_subscriptions.Listening.Add(Qualified(eventId));

		Assert.That(_demand.Evaluate(), Is.True);
	}

	[Test]
	public void A_listener_of_another_provider_does_not_demand_it()
	{
		_subscriptions.Listening.Add("some-other-provider::event");

		Assert.That(_demand.Evaluate(), Is.False);
	}

	[Test]
	public void A_wake_signal_re_evaluates_at_once()
	{
		_demand.Evaluate();
		_clients.Awake = true;

		_clients.RaiseWoken();

		Assert.That(_flips, Is.EqualTo(new[] { false, true }));
	}

	[Test]
	public void A_change_of_triggers_re_evaluates_at_once()
	{
		_demand.Evaluate();
		_subscriptions.Listening.Add(Qualified(MusicPlayerEventProvider.VolumeChangedEventId));

		_subscriptions.RaiseChanged();

		Assert.That(_flips, Is.EqualTo(new[] { false, true }));
	}

	private static string Qualified(string eventId)
	{
		return QualifiedId.Create(MusicPlayerEventProvider.ProviderIdValue,
				eventId,
				OwnerIdKind.HostProvider,
				LocalIdKind.Declared,
				"Event")
			.ToString();
	}

	private sealed class FakeClients : IUiClientActivity
	{
		public bool Awake { get; set; }

		public string? AskedScreenSaver { get; private set; }

		public event Action? MayHaveWoken;

		public bool AnyClientAwake(string? awakeScreenSaverId = null)
		{
			AskedScreenSaver = awakeScreenSaverId;

			return Awake;
		}

		public void RaiseWoken()
		{
			MayHaveWoken?.Invoke();
		}
	}

	private sealed class FakeSubscriptions : IEventSubscriptionIndex
	{
		public HashSet<string> Listening { get; } = new(StringComparer.Ordinal);

		public event Action? Changed;

		public bool HasSubscribers(string qualifiedEventId)
		{
			return Listening.Contains(qualifiedEventId);
		}

		public void RaiseChanged()
		{
			Changed?.Invoke();
		}

		public IReadOnlyList<EventSubscription> Find(string qualifiedEventId)
		{
			return [];
		}

		public EventSubscription? Find(EventTarget target)
		{
			return null;
		}

		public IReadOnlyList<EventSubscription> FindByProvider(string providerId)
		{
			return [];
		}

		public IReadOnlyCollection<string> ProviderIds()
		{
			return [];
		}

		public void Rebuild()
		{
		}

		public void ReindexWidget(Guid widgetId, string? widgetData)
		{
		}

		public void ReindexAutomation(Guid automationId, string? flows, bool enabled)
		{
		}

		public void Remove(EventTriggerOwner owner)
		{
		}
	}
}
