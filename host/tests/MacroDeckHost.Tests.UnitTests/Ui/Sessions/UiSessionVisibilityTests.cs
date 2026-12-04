using MacroDeck.Ui.Model.Surfaces;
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

	private void Create(string sessionId, string kind, string owner)
	{
		var outcome = _registry.Create(sessionId,
			"provider-" + kind,
			new UiSurface { Kind = kind, SessionMode = UiSessionModes.Shared },
			owner);

		Assert.That(outcome.Accepted, Is.True);
	}
}
