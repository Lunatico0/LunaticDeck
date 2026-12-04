using System.Text.Json;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeckHost.Application.Ui.Sessions;
using MacroDeckHost.Application.Ui.Transport;
using MacroDeckHost.Application.Ui.Transport.Messages.Actions;
using MacroDeckHost.Application.Ui.Transport.Messages.UiSessions;

namespace MacroDeckHost.Tests.UnitTests.Ui.Sessions;

[TestFixture]
internal sealed class UiSessionDeckPauseTests : UiSessionFixture
{
	private const string ClientId = "client-a";
	private const string Connection = "conn-a";

	private static UiSurface WidgetSurface()
	{
		return new UiSurface
		{
			Kind = UiSurfaceKinds.Widget,
			SessionMode = UiSessionModes.Shared,
			Attributes = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
			{
				[UiWidgetSurfaceAttributes.WidgetId] = JsonSerializer.SerializeToElement(Guid.NewGuid().ToString())
			}
		};
	}

	private async Task<string> OpenAndAttachAsync(StubUiSessionProvider provider, UiSurface surface)
	{
		var ticket = await Broker.OpenAsync(provider.ProviderId, surface, DeviceA, CancellationToken.None);
		Assert.That(ticket.Accepted, Is.True, "The session did not open.");
		Assert.That(Attach(ticket.SessionId, Connection).Accepted, Is.True);
		return ticket.SessionId;
	}

	private UiSendEventResponse Send(string sessionId, string name)
	{
		return Broker.SendEvent(new UiSendEventRequest { SessionId = sessionId, NodeId = "root", Name = name },
			Connection,
			ClientId);
	}

	private IReadOnlyList<ActionExecutionStatusEvent> StatusEventsToClient()
	{
		return
		[
			.. Transport.InGroup(UiClientGroups.For(ClientId))
				.Select(recorded => recorded.Message)
				.OfType<ActionExecutionStatusEvent>()
		];
	}

	[TestCase(UiComponentEvents.Press)]
	[TestCase(UiComponentEvents.Change)]
	[TestCase(UiComponentEvents.Tap)]
	public async Task A_widget_does_not_receive_a_device_event_while_the_deck_is_paused(string eventName)
	{
		var provider = AddProvider();
		var sessionId = await OpenAndAttachAsync(provider, WidgetSurface());
		DeckPause.SetPaused(true);

		var response = Send(sessionId, eventName);
		await SettleAsync();

		Assert.Multiple(() =>
		{
			Assert.That(response.Accepted, Is.True, "A paused deck drops the event silently, it does not refuse it.");
			Assert.That(provider.Events, Is.Empty, "The event reached the widget while the deck was paused.");
			Assert.That(StatusEventsToClient(), Is.Empty, "A paused deck tells no one about the dropped event.");
		});
	}

	[Test]
	public async Task A_widget_does_not_receive_a_hardware_press_while_the_deck_is_paused()
	{
		var provider = AddProvider();
		var sessionId = await OpenAndAttachAsync(provider, WidgetSurface());
		DeckPause.SetPaused(true);

		var dispatched = Broker.DispatchHostEvent(sessionId,
			new UiSessionEventCommand { NodeId = "root", Name = UiComponentEvents.Press });
		await SettleAsync();

		Assert.Multiple(() =>
		{
			Assert.That(dispatched, Is.True);
			Assert.That(provider.Events, Is.Empty, "The hardware press reached the widget while the deck was paused.");
		});
	}

	[Test]
	public async Task A_widget_still_learns_it_was_revealed_while_the_deck_is_paused()
	{
		var provider = AddProvider();
		var sessionId = await OpenAndAttachAsync(provider, WidgetSurface());
		DeckPause.SetPaused(true);

		var response = Send(sessionId, UiComponentEvents.Reveal);
		await WaitForAsync(() => provider.Events.Count == 1, "The reveal never reached the widget.");

		Assert.That(response.Accepted, Is.True);
	}

	[Test]
	public async Task A_widget_receives_the_press_again_once_the_deck_is_resumed()
	{
		var provider = AddProvider();
		var sessionId = await OpenAndAttachAsync(provider, WidgetSurface());
		DeckPause.SetPaused(true);
		Send(sessionId, UiComponentEvents.Press);
		DeckPause.SetPaused(false);

		Send(sessionId, UiComponentEvents.Press);
		await WaitForAsync(() => provider.Events.Count == 1, "The press never reached the widget.");
		await SettleAsync();

		Assert.That(provider.Events, Has.Count.EqualTo(1), "Only the press sent after resuming arrives.");
	}

	[Test]
	public async Task A_config_view_keeps_working_while_the_deck_is_paused()
	{
		var provider = AddProvider();
		var sessionId = await OpenAndAttachAsync(provider, Surface());
		DeckPause.SetPaused(true);

		Send(sessionId, UiComponentEvents.Press);

		await WaitForAsync(() => provider.Events.Count == 1, "The config view stopped receiving events.");
	}
}
