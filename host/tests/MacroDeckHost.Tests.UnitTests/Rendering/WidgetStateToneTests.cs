using System.Text.Json;
using MacroDeck.Localization;
using MacroDeck.Sdk.Actions;
using MacroDeckHost.Application.Rendering;
using MacroDeckHost.Application.Ui.Transport;
using MacroDeckHost.Application.Ui.Transport.Messages.Widgets;
using MacroDeckHost.Application.Widgets;

namespace MacroDeckHost.Tests.UnitTests.Rendering;

/// <summary>
/// A state's tone is never stored: it is read live from the provider's state definition and carried
/// beside the active state to open sessions, never to a legacy client.
/// </summary>
[TestFixture]
public class WidgetStateToneTests
{
	private static ActionStateDefinition State(string id, string? tone)
	{
		return new ActionStateDefinition(id, LocalizedText.FromLiteral(id))
		{
			DefaultAppearance = tone is null ? null : new ActionStateAppearance { Tone = tone }
		};
	}

	[Test]
	public void A_danger_state_resolves_danger_and_an_active_one_resolves_active()
	{
		var tones = WidgetStateTones.From([State("muted", "danger"), State("on", "active")]);

		Assert.Multiple(() =>
		{
			Assert.That(tones["muted"], Is.EqualTo("danger"));
			Assert.That(tones["on"], Is.EqualTo("active"));
		});
	}

	[Test]
	public void A_neutral_unknown_or_missing_tone_resolves_nothing()
	{
		var tones = WidgetStateTones.From([
			State("idle", "neutral"),
			State("odd", "purple"),
			State("loud", "DANGER"),
			State("plain", null)
		]);

		Assert.That(tones, Is.Empty);
	}

	[Test]
	public void A_resolution_reads_its_tones_from_the_provider_states()
	{
		var resolution = new WidgetStateResolution("muted", LocalizedText.FromLiteral("Muted"), [], false)
		{
			ProvidedStates = [State("unmuted", null), State("muted", "danger")]
		};

		Assert.That(resolution.Tones, Is.EqualTo(new Dictionary<string, string> { ["muted"] = "danger" }));
	}

	[Test]
	public async Task The_published_state_carries_the_tones_to_sessions_but_never_onto_the_wire()
	{
		var transport = new GroupRecordingTransport();
		var subscriptions = new WidgetStateSubscriptionTracker();
		var signals = new WidgetRenderSignals();
		var publisher = new WidgetStatePublisher(transport, subscriptions, signals);
		var widgetId = Guid.NewGuid();
		subscriptions.Add("conn-1", widgetId.ToString());
		WidgetStateUpdatedEvent? raised = null;
		using var subscription = signals.SubscribeState(widgetId.ToString(), evt => raised = evt);

		var result = new WidgetStateReconciliation("muted", LocalizedText.FromLiteral("Muted"), [], true, true, false)
		{
			Tones = new Dictionary<string, string> { ["muted"] = "danger" }
		};

		await publisher.PublishIfChanged(widgetId, result);

		var json = JsonSerializer.Serialize(transport.Sent.Single());

		Assert.Multiple(() =>
		{
			Assert.That(raised?.Tones?["muted"], Is.EqualTo("danger"));
			Assert.That(json, Does.Not.Contain("muted\":\"danger").And.Not.Contain("Tones").And.Not.Contain("tones"));
		});
	}

	private sealed class GroupRecordingTransport : IUiTransport
	{
		public List<WidgetStateUpdatedEvent> Sent { get; } = [];

		public Task SendToConnection<T>(string connectionId, T message, CancellationToken cancellationToken = default)
			where T : class
		{
			return Task.CompletedTask;
		}

		public Task AddToGroup(string connectionId, string group, CancellationToken cancellationToken = default)
		{
			return Task.CompletedTask;
		}

		public Task RemoveFromGroup(string connectionId, string group, CancellationToken cancellationToken = default)
		{
			return Task.CompletedTask;
		}

		public Task Send<T>(T message, CancellationToken cancellationToken = default)
			where T : class
		{
			return Task.CompletedTask;
		}

		public Task SendToGroup<T>(string group, T message, CancellationToken cancellationToken = default)
			where T : class
		{
			if (message is WidgetStateUpdatedEvent evt)
			{
				Sent.Add(evt);
			}

			return Task.CompletedTask;
		}
	}
}
