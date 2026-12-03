using System.Globalization;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Testing;
using MacroDeckHost.Integrations.LunaticAssist.Models;
using MacroDeckHost.Integrations.LunaticAssist.Widgets;
using MacroDeckHost.Integrations.LunaticShared;

namespace MacroDeckHost.Tests.UnitTests.LunaticAssist;

[TestFixture]
internal sealed class AssistWidgetViewTests
{
	private const string Widget = "Integrations.LunaticAssist.Widget.";

	private readonly List<string> _sent = [];

	[SetUp]
	public void SetUp()
	{
		_sent.Clear();
	}

	[Test]
	public void Small_ShowsTheAvatarTheBadgeAndAssist_AndNothingElse()
	{
		var host = Render(Waiting(2, "Revisá el PR", "Sí"), 1, 1);

		Assert.Multiple(() =>
		{
			Assert.That(Texts(host), Has.Some.Contains(Widget + "AvatarLetter"));
			Assert.That(Texts(host), Has.Some.Contains(Widget + "ShortName"));
			Assert.That(host.ByText("2"), Is.Not.Empty, "badge count");
			Assert.That(host.ByText("Revisá el PR"), Is.Empty, "no summary in 1x1");
			Assert.That(host.ByType(UiComponents.Button), Is.Empty, "no reply in 1x1");
		});
	}

	[Test]
	public void Wide_ShowsTheSummaryInTwoLines_AndOnlyTheFirstReply()
	{
		var host = Render(Waiting(1, "Revisá el PR", "Sí", "No"), 2, 1);

		var summary = host.ByText("Revisá el PR").Single();
		Assert.Multiple(() =>
		{
			Assert.That(summary.Number("maxLines"), Is.EqualTo(2));
			Assert.That(host.ByText("1"), Is.Not.Empty, "badge count");
			Assert.That(Buttons(host), Is.EqualTo(new[] { "Sí" }));
		});
	}

	[Test]
	public void Large_ShowsTheHeaderTheStateAndTheLastMessage()
	{
		var host = Render(Waiting(1, "Revisá el PR", "Sí", "No"), 2, 2);

		Assert.Multiple(() =>
		{
			Assert.That(Texts(host), Has.Some.Contains("Integrations.LunaticAssist.Name"));
			Assert.That(Texts(host), Has.Some.Contains(Widget + "Waiting"));
			Assert.That(host.ByText("Revisá el PR"), Is.Not.Empty);
			Assert.That(Buttons(host), Is.EqualTo(new[] { "Sí", "No" }));
		});
	}

	[TestCase(2, 24, 2)]
	[TestCase(2, 25, 1)]
	[TestCase(3, 36, 2)]
	[TestCase(3, 37, 1)]
	[TestCase(4, 48, 2)]
	[TestCase(4, 49, 1)]
	[TestCase(5, 48, 2)]
	[TestCase(5, 49, 1)]
	public void Large_ShowsTwoReplies_OnlyWhenEachFitsTwelveCharactersPerColumn(int columns, int length, int shown)
	{
		var longest = new string('a', length);
		var host = Render(Waiting(1, "Elegí", "Sí", longest), columns, 2);

		Assert.That(Buttons(host), Has.Count.EqualTo(shown));
	}

	[Test]
	public void Large_NeverShowsThreeReplies()
	{
		var host = Render(Waiting(1, "Elegí", "Sí", "No", "Después"), 4, 2);

		Assert.That(Buttons(host), Is.EqualTo(new[] { "Sí", "No" }));
	}

	[TestCase(1, 1)]
	[TestCase(2, 1)]
	[TestCase(2, 2)]
	public void Badge_IsHiddenAtZero(int columns, int rows)
	{
		var host = Render(Waiting(0, "Revisá el PR", "Sí"), columns, rows);

		Assert.That(Badges(host), Is.Empty);
	}

	[TestCase(1, 1)]
	[TestCase(2, 1)]
	[TestCase(2, 2)]
	public void Badge_ShowsTheCountOnRed(int columns, int rows)
	{
		var host = Render(Waiting(3, "Revisá el PR", "Sí"), columns, rows);

		Assert.That(Badges(host).Select(badge => badge.Text("color")), Is.EqualTo(new[] { LunaticPalette.Danger }));
	}

	[TestCase(AssistState.Waiting, LunaticPalette.Warning)]
	[TestCase(AssistState.Thinking, LunaticPalette.Info)]
	[TestCase(AssistState.Idle, LunaticPalette.Success)]
	[TestCase(AssistState.Error, LunaticPalette.InkMuted)]
	[TestCase(AssistState.Off, LunaticPalette.InkMuted)]
	public void Ring_TakesTheStateColor(AssistState state, string color)
	{
		var deck = new AssistDeck(state, 0, Last("Algo", []));
		var host = Render(deck, 1, 1);

		Assert.That(host.ByType(UiComponents.Shape).Where(node => node.Id.EndsWith(".ring", StringComparison.Ordinal))
				.Select(node => node.Text("strokeColor")),
			Is.EqualTo(new[] { color }));
	}

	[TestCase(AssistState.Waiting, "Waiting")]
	[TestCase(AssistState.Thinking, "Thinking")]
	[TestCase(AssistState.Idle, "Idle")]
	[TestCase(AssistState.Error, "Off")]
	[TestCase(AssistState.Off, "Off")]
	public void Large_NamesTheStateInWords(AssistState state, string word)
	{
		var host = Render(new AssistDeck(state, 0, Last("Algo", [])), 2, 2);

		Assert.That(Texts(host), Has.Some.Contains(Widget + word + "\""));
	}

	[Test]
	public void Thinking_ShowsWhatItIsDoing()
	{
		var host = Render(new AssistDeck(AssistState.Thinking, 0, Last("Corriendo los tests", [])), 2, 2);

		Assert.That(host.ByText("Corriendo los tests"), Is.Not.Empty);
	}

	// Rule 9: in 1x1 and 2x1 the state word is not drawn, so the avatar carries a glyph per state besides the color.
	[TestCase(1, 1)]
	[TestCase(2, 1)]
	public void EveryState_HasItsOwnIcon_NotOnlyAColor(int columns, int rows)
	{
		var expected = new Dictionary<AssistState, (string Icon, string Color)>
		{
			[AssistState.Waiting] = (UiIcons.MessageSquare, LunaticPalette.Warning),
			[AssistState.Thinking] = (UiIcons.DotsVertical, LunaticPalette.Info),
			[AssistState.Idle] = (UiIcons.Check, LunaticPalette.Success),
			[AssistState.Off] = (UiIcons.Power, LunaticPalette.InkMuted),
			[AssistState.Error] = (UiIcons.Power, LunaticPalette.InkMuted)
		};

		var drawn = expected.Keys.ToDictionary(state => state, state =>
		{
			var icons = Render(new AssistDeck(state, 1, Last("Hola", ["Sí"])), columns, rows)
				.ByType(UiComponents.Icon)
				.Where(node => node.Id.EndsWith(".stateIcon", StringComparison.Ordinal))
				.ToList();
			Assert.That(icons, Has.Count.EqualTo(1), $"{state} at {columns}x{rows}");
			return (Icon: icons[0].Text(UiComponentProperties.Icon), Color: icons[0].Text(UiComponentProperties.Color));
		});

		Assert.Multiple(() =>
		{
			foreach (var (state, want) in expected)
			{
				Assert.That(drawn[state].Icon, Is.EqualTo(want.Icon), $"{state} icon");
				Assert.That(drawn[state].Color, Is.EqualTo(want.Color), $"{state} color");
			}

			Assert.That(drawn.Where(pair => pair.Key != AssistState.Error).Select(pair => pair.Value.Icon),
				Is.Unique, "one glyph per state");
		});
	}

	// 07-lunatic-assist.md: quick replies only while it waits; replying to something already answered clutters the chat.
	[TestCase(AssistState.Thinking)]
	[TestCase(AssistState.Idle)]
	public void OnlyWaiting_OffersQuickReplies(AssistState state)
	{
		var deck = new AssistDeck(state, 1, Last("Listo", ["Sí", "No"]));

		foreach (var (columns, rows) in new[] { (2, 1), (2, 2), (4, 2) })
		{
			Assert.That(Buttons(Render(deck, columns, rows)), Is.Empty, $"{state} at {columns}x{rows}");
		}
	}

	[TestCase(AssistState.Off)]
	[TestCase(AssistState.Error)]
	public void Off_DimsTheWidget_SaysTheServerDoesNotAnswer_AndOffersNoReply(AssistState state)
	{
		var deck = new AssistDeck(state, 4, Last("Viejo", ["Sí", "No"]));

		foreach (var (columns, rows) in new[] { (1, 1), (2, 1), (2, 2) })
		{
			var host = Render(deck, columns, rows);

			Assert.Multiple(() =>
			{
				Assert.That(host.ById(AssistWidgetView.Root).Number("opacity"),
					Is.EqualTo(LunaticPalette.OfflineOpacity));
				Assert.That(Badges(host), Is.Empty);
				Assert.That(host.ByType(UiComponents.Button), Is.Empty);
				Assert.That(host.ByText("Viejo"), Is.Empty);
			});

			if (columns > 1)
			{
				Assert.That(Texts(host), Has.Some.Contains("Integrations.LunaticAssist.Errors.NotConnected"));
			}
		}
	}

	[Test]
	public void Online_IsNotDimmed()
	{
		var host = Render(Waiting(1, "Hola", "Sí"), 2, 2);

		Assert.That(host.ById(AssistWidgetView.Root).Number("opacity"), Is.EqualTo(1));
	}

	[Test]
	public void Idle_SaysWhenTheLastMessageArrived_InLocalTime_WithNoBadge()
	{
		var zone = TimeZoneInfo.CreateCustomTimeZone("ART", TimeSpan.FromHours(-3), "ART", "ART");
		var deck = new AssistDeck(AssistState.Idle, 2, Last("Listo", [], DateTimeOffset.Parse("2026-11-28T16:05:00Z", CultureInfo.InvariantCulture)));
		var host = Render(deck, 2, 2, zone);

		Assert.Multiple(() =>
		{
			Assert.That(Texts(host), Has.Some.Contains(Widget + "IdleSince").And.Contains("13:05"));
			Assert.That(Badges(host), Is.Empty);
			Assert.That(host.ByText("Listo"), Is.Empty);
		});
	}

	[Test]
	public void Idle_WithoutATimestamp_SaysOnlyThatNothingIsWaiting()
	{
		var host = Render(new AssistDeck(AssistState.Idle, 0, Last("Listo", [])), 2, 1);

		Assert.That(Texts(host), Has.Some.Contains(Widget + "IdleNoTime"));
	}

	[Test]
	public void PressingAReply_SendsItsText()
	{
		var host = Render(Waiting(1, "Elegí", "Sí", "No"), 2, 2);

		host.ByType(UiComponents.Button)[1].Raise(UiComponentEvents.Press);

		Assert.That(_sent, Is.EqualTo(new[] { "No" }));
	}

	[Test]
	public void Replies_KeepsTheFirstAlone_WhenTheSecondDoesNotFit()
	{
		Assert.Multiple(() =>
		{
			Assert.That(AssistWidgetView.Replies(["Sí", "No"], 2), Is.EqualTo(new[] { "Sí", "No" }));
			Assert.That(AssistWidgetView.Replies([new string('a', 25), "No"], 2), Is.EqualTo(new[] { new string('a', 25) }));
			Assert.That(AssistWidgetView.Replies(["Sí", "No", "Tal vez"], 4), Has.Count.EqualTo(2));
			Assert.That(AssistWidgetView.Replies([], 2), Is.Empty);
			Assert.That(AssistWidgetView.ReplyCharsPerColumn, Is.EqualTo(12));
		});
	}

	private UiTestHost Render(AssistDeck deck, int columns, int rows, TimeZoneInfo? zone = null)
	{
		var state = new UiState<AssistWidgetState>(AssistWidgetStateResolver.Resolve(deck, zone ?? TimeZoneInfo.Utc));
		var host = UiTestHost.Render(AssistWidgetView.Build(state, Reply),
			new UiSurface { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared });
		host.SetBox(columns, rows);
		return host;
	}

	private UiEventOutcome Reply(string text)
	{
		_sent.Add(text);
		return UiEventOutcome.Accepted;
	}

	private static AssistDeck Waiting(int unanswered, string summary, params string[] suggestions)
	{
		return new AssistDeck(AssistState.Waiting, unanswered, Last(summary, suggestions));
	}

	private static AssistLast Last(string summary, IReadOnlyList<string> suggestions, DateTimeOffset? at = null)
	{
		return new AssistLast("c-1", summary, summary, suggestions, at);
	}

	private static List<string> Texts(UiTestHost host)
	{
		return [.. host.ByType(UiComponents.Text).Select(node => node.Property("text")?.GetRawText() ?? string.Empty)];
	}

	private static List<string?> Buttons(UiTestHost host)
	{
		return
		[
			.. host.ByType(UiComponents.Button)
				.Select(button => button.Children.Select(child => child.Text("text")).FirstOrDefault(text => text is not null))
		];
	}

	private static List<UiTestNode> Badges(UiTestHost host)
	{
		return [.. host.ByType(UiComponents.Shape).Where(node => node.Id.EndsWith(".badgeDot", StringComparison.Ordinal))];
	}
}
