using System.Text.Json;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeckHost.Application.ScreenSavers;
using MacroDeckHost.Application.Ui.Sessions;

namespace MacroDeckHost.Tests.UnitTests.Ui.Sessions;

[TestFixture]
public class UiSessionVisibilityTests
{
	private const string Device = "device-1";
	private const string WidgetSession = "0193b0c0aa0b7c3e8d1f2a3b4c5d6e01";
	private const string RestSession = "0193b0c0aa0b7c3e8d1f2a3b4c5d6e02";
	private const string OtherRestSession = "0193b0c0aa0b7c3e8d1f2a3b4c5d6e03";

	private UiSessionRegistry _registry = null!;
	private UiSessionVisibility _visibility = null!;

	[SetUp]
	public void SetUp()
	{
		_registry = new UiSessionRegistry(TimeProvider.System);
		_visibility = new UiSessionVisibility(_registry);
		Create(WidgetSession, UiSurfaceKinds.Widget, Device);
	}

	[TearDown]
	public void TearDown()
	{
		_registry.Dispose();
	}

	[Test]
	public void A_session_with_no_attached_connection_is_not_visible()
	{
		Assert.That(_visibility.IsVisible(WidgetSession), Is.False);
	}

	[Test]
	public void An_unknown_session_is_not_visible()
	{
		Assert.That(_visibility.IsVisible("0193b0c0aa0b7c3e8d1f2a3b4c5d6eff"), Is.False);
	}

	[Test]
	public void An_attached_connection_without_a_screensaver_makes_it_visible()
	{
		_registry.Attach(WidgetSession, "conn-1", Device);

		Assert.That(_visibility.IsVisible(WidgetSession), Is.True);
	}

	[Test]
	public void A_connection_resting_on_its_screensaver_does_not_count()
	{
		_registry.Attach(WidgetSession, "conn-1", Device);
		Create(RestSession, UiSurfaceKinds.ScreenSaver, Device);
		_registry.Attach(RestSession, "conn-1", Device);

		Assert.That(_visibility.IsVisible(WidgetSession), Is.False);
	}

	[Test]
	public void One_awake_connection_is_enough_when_another_one_rests()
	{
		_registry.Attach(WidgetSession, "conn-1", Device);
		_registry.Attach(WidgetSession, "conn-2", Device);
		Create(RestSession, UiSurfaceKinds.ScreenSaver, Device);
		_registry.Attach(RestSession, "conn-1", Device);

		Assert.That(_visibility.IsVisible(WidgetSession), Is.True);
	}

	[Test]
	public void The_end_of_a_screensaver_on_an_attached_connection_raises_the_callback()
	{
		_registry.Attach(WidgetSession, "conn-1", Device);
		Create(RestSession, UiSurfaceKinds.ScreenSaver, Device);
		_registry.Attach(RestSession, "conn-1", Device);
		var raised = 0;
		using var subscription = _visibility.SubscribeRestEnded(WidgetSession, () => raised++);

		_registry.TryClose(RestSession, "awake");

		Assert.Multiple(() =>
		{
			Assert.That(raised, Is.EqualTo(1));
			Assert.That(_visibility.IsVisible(WidgetSession), Is.True);
		});
	}

	[Test]
	public void The_end_of_another_device_screensaver_or_of_a_non_screensaver_session_is_ignored()
	{
		_registry.Attach(WidgetSession, "conn-1", Device);
		Create(OtherRestSession, UiSurfaceKinds.ScreenSaver, "device-2");
		_registry.Attach(OtherRestSession, "conn-9", "device-2");
		Create(RestSession, UiSurfaceKinds.Widget, Device);
		_registry.Attach(RestSession, "conn-1", Device);
		var raised = 0;
		using var subscription = _visibility.SubscribeRestEnded(WidgetSession, () => raised++);

		_registry.TryClose(OtherRestSession, "awake");
		_registry.TryClose(RestSession, "closed");

		Assert.That(raised, Is.Zero);
	}

	[Test]
	public void A_disposed_subscription_is_not_raised_again()
	{
		_registry.Attach(WidgetSession, "conn-1", Device);
		Create(RestSession, UiSurfaceKinds.ScreenSaver, Device);
		_registry.Attach(RestSession, "conn-1", Device);
		var raised = 0;
		var subscription = _visibility.SubscribeRestEnded(WidgetSession, () => raised++);

		subscription.Dispose();
		_registry.TryClose(RestSession, "awake");

		Assert.That(raised, Is.Zero);
	}

	[Test]
	public void A_new_connection_attaching_to_the_session_raises_the_attach_callback()
	{
		Create(RestSession, UiSurfaceKinds.Widget, Device);
		var raised = 0;
		using var subscription = _visibility.SubscribeAttached(WidgetSession, () => raised++);

		_registry.Attach(RestSession, "conn-9", Device);
		Assert.That(raised, Is.Zero, "an attach to another session is not ours");

		_registry.Attach(WidgetSession, "conn-1", Device);
		_registry.Attach(WidgetSession, "conn-1", Device);

		Assert.That(raised, Is.EqualTo(1), "a repeated attach of the same connection is not a new one");
	}

	[Test]
	public void A_disposed_attach_subscription_is_not_raised_again()
	{
		var raised = 0;
		var subscription = _visibility.SubscribeAttached(WidgetSession, () => raised++);

		subscription.Dispose();
		_registry.Attach(WidgetSession, "conn-1", Device);

		Assert.That(raised, Is.Zero);
	}

	[Test]
	public void No_client_is_awake_without_any_attached_connection()
	{
		Assert.That(_visibility.AnyClientAwake(), Is.False);
	}

	[Test]
	public void A_connection_on_a_normal_session_is_an_awake_client()
	{
		_registry.Attach(WidgetSession, "conn-1", Device);

		Assert.That(_visibility.AnyClientAwake(), Is.True);
	}

	[Test]
	public void A_client_resting_on_a_screensaver_is_not_awake()
	{
		_registry.Attach(WidgetSession, "conn-1", Device);
		CreateRest(RestSession, BuiltInScreenSavers.LunaticRest);
		_registry.Attach(RestSession, "conn-1", Device);

		Assert.Multiple(() =>
		{
			Assert.That(_visibility.AnyClientAwake(), Is.False);
			Assert.That(_visibility.AnyClientAwake(BuiltInScreenSavers.NowPlaying), Is.False,
				"the rest screen shows no music, so it is not a consumer");
		});
	}

	[Test]
	public void A_client_resting_on_the_named_screensaver_counts_as_awake()
	{
		_registry.Attach(WidgetSession, "conn-1", Device);
		CreateRest(RestSession, BuiltInScreenSavers.NowPlaying);
		_registry.Attach(RestSession, "conn-1", Device);

		Assert.Multiple(() =>
		{
			Assert.That(_visibility.AnyClientAwake(), Is.False, "it still rests for everyone else");
			Assert.That(_visibility.AnyClientAwake(BuiltInScreenSavers.NowPlaying), Is.True);
		});
	}

	[Test]
	public void One_awake_client_is_enough_when_another_rests()
	{
		_registry.Attach(WidgetSession, "conn-1", Device);
		_registry.Attach(WidgetSession, "conn-2", Device);
		CreateRest(RestSession, BuiltInScreenSavers.LunaticRest);
		_registry.Attach(RestSession, "conn-1", Device);

		Assert.That(_visibility.AnyClientAwake(), Is.True);
	}

	[Test]
	public void The_wake_signal_is_raised_on_an_attach_and_on_the_end_of_a_screensaver_only()
	{
		var raised = 0;
		_visibility.MayHaveWoken += () => raised++;
		CreateRest(RestSession, BuiltInScreenSavers.LunaticRest);

		_registry.Attach(WidgetSession, "conn-1", Device);
		_registry.Attach(RestSession, "conn-1", Device);
		Assert.That(raised, Is.EqualTo(2));

		_registry.TryClose(RestSession, "awake");
		Assert.That(raised, Is.EqualTo(3));

		_registry.TryClose(WidgetSession, "closed");
		Assert.That(raised, Is.EqualTo(3), "the end of a normal session wakes nobody");
	}

	private void CreateRest(string sessionId, string screenSaverId)
	{
		var outcome = _registry.Create(sessionId,
			"provider-" + UiSurfaceKinds.ScreenSaver,
			new UiSurface
			{
				Kind = UiSurfaceKinds.ScreenSaver,
				SessionMode = UiSessionModes.Shared,
				Attributes = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
				{
					[UiScreenSaverSurfaceAttributes.ScreenSaverId] = JsonSerializer.SerializeToElement(screenSaverId)
				}
			},
			Device);

		Assert.That(outcome.Accepted, Is.True);
	}

	private void Create(string sessionId, string kind, string owner)
	{
		var outcome = _registry.Create(sessionId,
			"provider-" + kind,
			new UiSurface { Kind = kind, SessionMode = UiSessionModes.Shared },
			owner);

		Assert.That(outcome.Accepted, Is.True);
	}
}
