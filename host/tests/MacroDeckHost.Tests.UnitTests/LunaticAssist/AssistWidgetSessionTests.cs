using System.Text.Json;
using MacroDeck.Sdk.Ui;
using MacroDeck.Sdk.Widgets;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Widgets;
using MacroDeckHost.Integrations.LunaticAssist;
using MacroDeckHost.Integrations.LunaticAssist.Actions;
using MacroDeckHost.Integrations.LunaticAssist.Models;
using MacroDeckHost.Integrations.LunaticAssist.Widgets;
using MacroDeckHost.Tests.UnitTests.Calendar;

namespace MacroDeckHost.Tests.UnitTests.LunaticAssist;

[TestFixture]
internal sealed class AssistWidgetSessionTests
{
	[Test]
	public void TheIntegration_OffersTheAssistWidget()
	{
		using var assist = new LunaticAssistIntegration();

		Assert.Multiple(() =>
		{
			Assert.That(((IWidgetTypeProvider)assist).GetWidgetTypes().Select(type => type.Id),
				Is.EqualTo(new[] { AssistWidgetType.LocalId }));
			Assert.That(AssistWidgetType.QualifiedId,
				Is.EqualTo(LunaticAssistIntegration.IntegrationId + "::" + AssistWidgetType.LocalId));
		});
	}

	[Test]
	public async Task TheProvider_OpensOnlyTheAssistWidget()
	{
		var provider = new AssistUiProvider(new FakeSource());

		await using var assist = await OpenAsync(provider, AssistWidgetType.QualifiedId);
		var other = await provider.CreateSessionAsync(Request("app.macro-deck.ping::ping-status"), CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(assist, Is.Not.Null);
			Assert.That(other, Is.Null);
		});
	}

	[Test]
	public async Task TheSample_ShowsAMessageWithoutAServer()
	{
		var provider = new AssistUiProvider(new FakeSource());

		await using var session = await OpenAsync(provider, AssistWidgetType.QualifiedId, sample: true);

		Assert.That(CalendarTree.Texts(session!.BuildTree().Root), Is.Not.Empty);
	}

	[Test]
	public async Task TheSession_FollowsTheDeck()
	{
		var source = new FakeSource { Current = AssistDeck.Off };
		await using var session = await OpenAsync(new AssistUiProvider(source), AssistWidgetType.QualifiedId);

		source.Publish(new AssistDeck(AssistState.Waiting, 1,
			new AssistLast("c-9", "Revisá el PR", "Revisá el PR", ["Sí"], null)));

		Assert.That(CalendarTree.Texts(session!.BuildTree().Root), Does.Contain("Revisá el PR"));
	}

	[Test]
	public async Task PressingAReply_SendsItThroughTheReplyAction()
	{
		var source = new FakeSource
		{
			Current = new AssistDeck(AssistState.Waiting, 1,
				new AssistLast("c-9", "Revisá el PR", "Revisá el PR", ["Sí"], null))
		};
		await using var session = (AssistWidgetSession)(await OpenAsync(new AssistUiProvider(source),
			AssistWidgetType.QualifiedId))!;

		var outcome = session.Press("Sí");
		await source.SentOnce.Task.WaitAsync(TimeSpan.FromSeconds(5));

		Assert.Multiple(() =>
		{
			Assert.That(outcome.IsAccepted, Is.True);
			Assert.That(source.Sent, Is.EqualTo(new[] { ("c-9", "Sí") }));
		});
	}

	[Test]
	public async Task PressingAReply_WhileOff_IsRejected()
	{
		var source = new FakeSource { Current = AssistDeck.Off };
		await using var session = (AssistWidgetSession)(await OpenAsync(new AssistUiProvider(source),
			AssistWidgetType.QualifiedId))!;

		Assert.Multiple(() =>
		{
			Assert.That(session.Press("Sí").IsAccepted, Is.False);
			Assert.That(source.Sent, Is.Empty);
		});
	}

	private static async Task<IUiSession?> OpenAsync(AssistUiProvider provider, string widgetType, bool sample = false)
	{
		return await provider.CreateSessionAsync(Request(widgetType, sample), CancellationToken.None);
	}

	private static UiSessionRequest Request(string widgetType, bool sample = false)
	{
		var attributes = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
		{
			[UiWidgetSurfaceAttributes.WidgetType] = JsonSerializer.SerializeToElement(widgetType),
			[UiWidgetSurfaceAttributes.Data] = JsonSerializer.SerializeToElement(new { })
		};

		if (sample)
		{
			attributes[UiWidgetSurfaceAttributes.Sample] = JsonSerializer.SerializeToElement(true);
		}

		return new UiSessionRequest
		{
			Surface = new UiSurface
			{
				Kind = sample ? UiSurfaceKinds.Preview : UiSurfaceKinds.Widget,
				SessionMode = UiSessionModes.Shared,
				Attributes = attributes
			},
			UiModelVersion = 1
		};
	}

	private sealed class FakeSource : IAssistDeckSource
	{
		public AssistDeck Current { get; set; } = AssistDeck.Off;

		public List<(string, string)> Sent { get; } = [];

		public TaskCompletionSource SentOnce { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public event EventHandler? Changed;

		public void Publish(AssistDeck deck)
		{
			Current = deck;
			Changed?.Invoke(this, EventArgs.Empty);
		}

		public Task<AssistSendOutcome> SendAsync(string conversationId, string text, CancellationToken cancellationToken)
		{
			lock (Sent)
			{
				Sent.Add((conversationId, text));
			}

			SentOnce.TrySetResult();
			return Task.FromResult(AssistSendOutcome.Sent);
		}
	}
}
