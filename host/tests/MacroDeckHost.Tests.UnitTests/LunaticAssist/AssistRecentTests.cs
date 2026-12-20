using System.Text.Json;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Events;
using MacroDeck.Ui.Model.Nodes;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Testing;
using MacroDeck.Ui.Widgets;
using MacroDeckHost.Integrations.LunaticAssist.Actions;
using MacroDeckHost.Integrations.LunaticAssist.Models;
using MacroDeckHost.Integrations.LunaticAssist.Protocol;
using MacroDeckHost.Integrations.LunaticAssist.Widgets;
using MacroDeckHost.Tests.UnitTests.Calendar;

namespace MacroDeckHost.Tests.UnitTests.LunaticAssist;

// The widget can swipe between the last few messages the server reports in "recent". Without that field, or with
// one message, it behaves exactly as it did before.
[TestFixture]
internal sealed class AssistRecentTests
{
	private const string Widget = "Integrations.LunaticAssist.Widget.";

	// ---- reading "recent" -------------------------------------------------------------------------------------

	[Test]
	public void ParseDeck_ReadsRecent_NewestFirst()
	{
		var deck = AssistProtocol.ParseDeck("""
			{"version":1,"state":"waiting","unanswered":1,
			"last":{"conversationId":"c-1","summary":"uno"},
			"recent":[
			 {"conversationId":"c-1","summary":"uno","title":"T1","suggestions":["a"],"ts":"2026-11-28T15:41:00Z"},
			 {"conversationId":"c-2","summary":"dos","content":"cuerpo","suggestions":["b","c"]}]}
			""");

		Assert.Multiple(() =>
		{
			Assert.That(deck!.Recent, Has.Count.EqualTo(2));
			Assert.That(deck.Recent![0].ConversationId, Is.EqualTo("c-1"));
			Assert.That(deck.Recent[0].Title, Is.EqualTo("T1"));
			Assert.That(deck.Recent[1].ConversationId, Is.EqualTo("c-2"));
			Assert.That(deck.Recent[1].Suggestions, Is.EqualTo(new[] { "b", "c" }));
			Assert.That(deck.Messages.Select(message => message.ConversationId), Is.EqualTo(new[] { "c-1", "c-2" }));
		});
	}

	[TestCase("""{"version":1,"state":"idle","last":{"conversationId":"c-1","summary":"uno"}}""")]
	[TestCase("""{"version":1,"state":"idle","last":{"conversationId":"c-1","summary":"uno"},"recent":[]}""")]
	[TestCase("""{"version":1,"state":"idle","last":{"conversationId":"c-1","summary":"uno"},"recent":"x"}""")]
	[TestCase("""{"version":1,"state":"idle","last":{"conversationId":"c-1","summary":"uno"},"recent":{"a":1}}""")]
	[TestCase("""{"version":1,"state":"idle","last":{"conversationId":"c-1","summary":"uno"},"recent":[1,"x",null,[],{}]}""")]
	public void ParseDeck_WithoutAUsableRecent_FallsBackToLast(string json)
	{
		var deck = AssistProtocol.ParseDeck(json);

		Assert.Multiple(() =>
		{
			Assert.That(deck, Is.Not.Null);
			Assert.That(deck!.Messages, Has.Count.EqualTo(1));
			Assert.That(deck.Messages[0].ConversationId, Is.EqualTo("c-1"));
		});
	}

	[Test]
	public void ParseDeck_SkipsInvalidElementsOfRecent_AndKeepsFive()
	{
		var items = string.Join(",", Enumerable.Range(1, 8).Select(n => $$"""{"conversationId":"c-{{n}}","summary":"m{{n}}"}"""));
		var deck = AssistProtocol.ParseDeck($$"""{"version":1,"state":"idle","recent":[7,{{items}},"x"]}""");

		Assert.That(deck!.Messages.Select(message => message.ConversationId),
			Is.EqualTo(new[] { "c-1", "c-2", "c-3", "c-4", "c-5" }));
	}

	// ---- what the state shows ---------------------------------------------------------------------------------

	[Test]
	public void State_TakesTheVisibleMessage_AndClampsTheIndex()
	{
		var deck = Deck(3);

		var first = AssistWidgetStateResolver.Resolve(deck, TimeZoneInfo.Utc);
		var second = AssistWidgetStateResolver.Resolve(deck, TimeZoneInfo.Utc, 1);
		var far = AssistWidgetStateResolver.Resolve(deck, TimeZoneInfo.Utc, 99);
		var negative = AssistWidgetStateResolver.Resolve(deck, TimeZoneInfo.Utc, -4);

		Assert.Multiple(() =>
		{
			Assert.That(first.Summary, Is.EqualTo("m1"));
			Assert.That(first.ConversationId, Is.EqualTo("c-1"));
			Assert.That(first.Count, Is.EqualTo(3));
			Assert.That(second.Summary, Is.EqualTo("m2"));
			Assert.That(second.Suggestions, Is.EqualTo(new[] { "r2" }));
			Assert.That(second.Title, Is.EqualTo("t2"));
			Assert.That(second.Index, Is.EqualTo(1));
			Assert.That(far.Index, Is.EqualTo(2));
			Assert.That(far.Summary, Is.EqualTo("m3"));
			Assert.That(negative.Index, Is.EqualTo(0));
		});
	}

	[Test]
	public void State_WithOneMessage_HasNoIndicator()
	{
		var one = AssistWidgetStateResolver.Resolve(Deck(1), TimeZoneInfo.Utc);
		var many = AssistWidgetStateResolver.Resolve(Deck(2), TimeZoneInfo.Utc);

		Assert.Multiple(() =>
		{
			Assert.That(one.ShowsPosition, Is.False);
			Assert.That(many.ShowsPosition, Is.True);
		});
	}

	// ---- the indicator ----------------------------------------------------------------------------------------

	[Test]
	public void Indicator_IsAbsentWithOneMessage()
	{
		var host = Render(Deck(1), 3, 2, out _);

		Assert.Multiple(() =>
		{
			Assert.That(Dots(host), Is.Empty);
			Assert.That(Flat(host).Select(node => Prop(node, "text") ?? ""),
				Has.None.Contains("MessagePosition"));
		});
	}

	// The tree carries every responsive variant, so each case looks at the one its box picks.
	[TestCase(3, 2, 2, "large3")]
	[TestCase(2, 1, 2, "wide")]
	[TestCase(3, 3, 5, "large3")]
	[TestCase(2, 2, 3, "large2")]
	public void Indicator_DrawsOneDotPerMessage_AndOneIsDrawnActive(int columns, int rows, int count, string layout)
	{
		var host = Render(Deck(count), columns, rows, out _);
		var nodes = Flat(host).Where(node => node.Id.Contains("." + layout + ".", StringComparison.Ordinal)).ToList();

		Assert.Multiple(() =>
		{
			Assert.That(nodes.Count(node => IsDot(node, "On")), Is.EqualTo(1));
			Assert.That(nodes.Count(node => IsDot(node, "On") || IsDot(node, "Off")), Is.EqualTo(count));
			Assert.That(nodes.Any(node => Prop(node, "modifiers")?.Contains("MessagePosition") == true),
				Is.True, "the indicator has an accessible label");
		});
	}

	[Test]
	public void Indicator_TheActiveDotIsLargerThanTheOthers()
	{
		var host = Render(Deck(3), 3, 2, out var state);
		Assert.That(state.Value.Index, Is.EqualTo(0));

		var nodes = Flat(host).Where(node => node.Id.Contains(".large3.", StringComparison.Ordinal)).ToList();
		var on = nodes.Single(node => IsDotFrame(node, "On"));
		var off = nodes.First(node => IsDotFrame(node, "Off"));

		Assert.Multiple(() =>
		{
			Assert.That(Prop(on, "frame"), Is.Not.Null);
			Assert.That(Prop(on, "frame"), Is.Not.EqualTo(Prop(off, "frame")));
		});
	}

	[Test]
	public void TheTile_DeclaresSwipe()
	{
		var host = Render(Deck(3), 3, 2, out _);

		Assert.That(Flat(host).Any(node => Prop(node, UiComponentProperties.Events)?.Contains("swipe") == true),
			Is.True);
	}

	[Test]
	public void OnlyTheSizesThatShowAMessageListenToSwipe_SoTheOneByOneKeepsItsClickAction()
	{
		var host = Render(Deck(3), 1, 1, out _);

		var listeners = Flat(host)
			.Where(node => Prop(node, UiComponentProperties.Events)?.Contains("swipe") == true)
			.Select(node => node.Id)
			.ToList();

		Assert.Multiple(() =>
		{
			Assert.That(listeners, Has.Count.EqualTo(4));
			Assert.That(listeners, Has.None.Matches<string>(id => id.Contains("small", StringComparison.OrdinalIgnoreCase)));
		});
	}

	// ---- the session ------------------------------------------------------------------------------------------

	[Test]
	public async Task SwipeLeft_ShowsTheNextOlderMessage_SwipeRightGoesBack_AndItStopsAtTheEnds()
	{
		var source = new FakeSource(Deck(3));
		await using var session = Open(source);

		Assert.That(Visible(session), Is.EqualTo("m1"));

		Swipe(session, "right");
		Assert.That(Visible(session), Is.EqualTo("m1"), "no wrap before the newest");

		Swipe(session, "left");
		Assert.That(Visible(session), Is.EqualTo("m2"));
		Swipe(session, "left");
		Assert.That(Visible(session), Is.EqualTo("m3"));
		Swipe(session, "left");
		Assert.That(Visible(session), Is.EqualTo("m3"), "no wrap after the oldest");

		Swipe(session, "right");
		Assert.That(Visible(session), Is.EqualTo("m2"));
	}

	[Test]
	public async Task SwipeUpOrDown_OrAnUnknownDirection_DoesNothing()
	{
		await using var session = Open(new FakeSource(Deck(3)));

		Swipe(session, "up");
		Swipe(session, "down");
		Swipe(session, "sideways");

		Assert.That(Visible(session), Is.EqualTo("m1"));
	}

	[Test]
	public async Task WithOneMessage_SwipingChangesNothing()
	{
		await using var session = Open(new FakeSource(Deck(1)));

		Swipe(session, "left");

		Assert.That(Visible(session), Is.EqualTo("m1"));
	}

	[Test]
	public async Task ANewMessage_BringsTheIndexBackToTheNewest()
	{
		var source = new FakeSource(Deck(3));
		await using var session = Open(source);
		Swipe(session, "left");
		Swipe(session, "left");
		Assert.That(Visible(session), Is.EqualTo("m3"));

		source.Publish(Deck(3, newest: 10));

		Assert.That(Visible(session), Is.EqualTo("m10"));
	}

	[Test]
	public async Task TheSameNewestMessage_KeepsTheIndex()
	{
		var source = new FakeSource(Deck(3));
		await using var session = Open(source);
		Swipe(session, "left");

		source.Publish(new AssistDeck(AssistState.Waiting, 2, Deck(3).Recent![0], Deck(3).Recent));

		Assert.That(Visible(session), Is.EqualTo("m2"));
	}

	[Test]
	public async Task AShorterList_ClampsTheIndex()
	{
		var source = new FakeSource(Deck(3));
		await using var session = Open(source);
		Swipe(session, "left");
		Swipe(session, "left");

		source.Publish(Deck(2));

		Assert.That(Visible(session), Is.EqualTo("m2"));
	}

	[Test]
	public async Task AReply_GoesToTheConversationOfTheVisibleMessage_WithItsOwnSuggestions()
	{
		var source = new FakeSource(Deck(3));
		await using var session = Open(source);
		Swipe(session, "left");

		var pill = Buttons(session).First(button => button.Label == "r2");
		CalendarTree.Press(session, pill.Node);
		await source.SentOnce.Task.WaitAsync(TimeSpan.FromSeconds(5));

		Assert.Multiple(() =>
		{
			Assert.That(source.Sent, Is.EqualTo(new[] { ("c-2", "r2") }));
			Assert.That(Buttons(session).Select(button => button.Label), Does.Not.Contain("r1"));
		});
	}

	[Test]
	public async Task AReply_OnTheNewestMessage_StillGoesToTheLastConversation()
	{
		var source = new FakeSource(Deck(3));
		await using var session = Open(source);

		var pill = Buttons(session).First(button => button.Label == "r1");
		CalendarTree.Press(session, pill.Node);
		await source.SentOnce.Task.WaitAsync(TimeSpan.FromSeconds(5));

		Assert.That(source.Sent, Is.EqualTo(new[] { ("c-1", "r1") }));
	}

	// ---- helpers ----------------------------------------------------------------------------------------------

	private static AssistDeck Deck(int count, int newest = 1)
	{
		var messages = Enumerable.Range(0, count)
			.Select(offset =>
			{
				var n = newest + offset;
				return new AssistLast($"c-{n}", $"m{n}", $"body {n}", [$"r{n}"], new DateTimeOffset(2026, 11, 28, 15, 0, 0, TimeSpan.Zero).AddMinutes(-n),
					$"t{n}");
			})
			.ToList();

		return new AssistDeck(AssistState.Waiting, 2, messages[0], messages);
	}

	private static IEnumerable<UiNode> Flat(UiTestHost host)
	{
		return CalendarTree.Flatten(host.Tree.Root);
	}

	private static string? Prop(UiNode node, string key)
	{
		return node.Properties.TryGetValue(key, out var value) ? value.GetRawText() : null;
	}

	private static bool IsDot(UiNode node, string kind)
	{
		return global::System.Text.RegularExpressions.Regex.IsMatch(node.Id, @"\.dot\d" + kind + "$");
	}

	private static bool IsDotFrame(UiNode node, string kind)
	{
		return global::System.Text.RegularExpressions.Regex.IsMatch(node.Id, @"\.dot\d" + kind + "Frame$");
	}

	private static List<UiNode> Dots(UiTestHost host)
	{
		return [.. Flat(host).Where(node => IsDot(node, "On") || IsDot(node, "Off"))];
	}

	private static UiTestHost Render(AssistDeck deck, int columns, int rows, out UiState<AssistWidgetState> state)
	{
		state = new UiState<AssistWidgetState>(AssistWidgetStateResolver.Resolve(deck, TimeZoneInfo.Utc));
		var host = UiTestHost.Render(
			AssistWidgetView.Build(state, _ => UiEventOutcome.Accepted, UiWidgetSafeArea.DefaultCornerRadius, null, null,
				_ => UiEventOutcome.Accepted),
			new UiSurface { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared });
		host.SetBox(columns, rows);
		return host;
	}

	private static AssistWidgetSession Open(FakeSource source)
	{
		return new AssistWidgetSession(
			new UiSurface { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared },
			source,
			TimeZoneInfo.Utc);
	}

	private static void Swipe(AssistWidgetSession session, string direction)
	{
		var node = CalendarTree.Flatten(session.BuildTree().Root)
			.FirstOrDefault(candidate => candidate.Properties.TryGetValue(UiComponentProperties.Events, out var events) &&
				events.GetRawText().Contains("swipe", StringComparison.Ordinal))
			?? throw new AssertionException("No node declares swipe.");

		session.Dispatch(new UiEvent
		{
			NodeId = node.Id,
			Name = UiComponentEvents.Swipe,
			Data = JsonSerializer.SerializeToElement(direction)
		});
	}

	private static string? Visible(AssistWidgetSession session)
	{
		return CalendarTree.Flatten(session.BuildTree().Root)
			.Select(node => CalendarTree.Text(node))
			.FirstOrDefault(text => text is not null && text.StartsWith('m') && text.Length <= 3 && char.IsDigit(text[^1]));
	}

	private static List<(UiNode Node, string? Label)> Buttons(AssistWidgetSession session)
	{
		return
		[
			.. CalendarTree.Flatten(session.BuildTree().Root)
				.Where(node => node.Type == UiComponents.Button)
				.Select(node => (node, node.Children.Select(child => CalendarTree.Text(child)).FirstOrDefault(text => text is not null)))
		];
	}

	private sealed class FakeSource(AssistDeck deck) : IAssistDeckSource
	{
		public AssistDeck Current { get; private set; } = deck;

		public List<(string, string)> Sent { get; } = [];

		public TaskCompletionSource SentOnce { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public event EventHandler? Changed;

		public void Publish(AssistDeck next)
		{
			Current = next;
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
