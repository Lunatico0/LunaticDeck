using System.Globalization;
using System.Text.Json;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Resources;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Testing;
using MacroDeck.Ui.Widgets;
using MacroDeckHost.Application.Ui.Resources;
using MacroDeckHost.Integrations.LunaticAssist;
using MacroDeckHost.Integrations.LunaticAssist.Models;
using MacroDeckHost.Integrations.LunaticAssist.Widgets;
using MacroDeckHost.LunaticDesign;

namespace MacroDeckHost.Tests.UnitTests.LunaticAssist;

[TestFixture]
internal sealed class AssistWidgetViewTests
{
	private const string Widget = "Integrations.LunaticAssist.Widget.";

	private readonly List<string> _sent = [];

	private BuiltInUiResources _resources = null!;
	private UiResource? _icon;

	[SetUp]
	public async Task SetUp()
	{
		_sent.Clear();
		_resources = new BuiltInUiResources(LunaticAssistIntegration.IntegrationId,
			new UiResourceStore(),
			typeof(LunaticAssistIntegration));
		_icon = await AssistWidgetIcons.ResolveAsync(_resources, CancellationToken.None);
	}

	[Test]
	public void Small_ShowsTheAvatarTheBadgeAndAssist_AndNothingElse()
	{
		var host = Render(Waiting(2, "Revisá el PR", "Sí"), 1, 1);

		Assert.Multiple(() =>
		{
			Assert.That(Texts(host), Has.Some.Contains(Widget + "ShortName"));
			Assert.That(host.ByText("2"), Is.Not.Empty, "badge count");
			Assert.That(host.ByText("Revisá el PR"), Is.Empty, "no summary in 1x1");
			Assert.That(host.ByType(UiComponents.Button), Is.Empty, "no reply in 1x1");
		});
	}

	[Test]
	public void Wide_ShowsTheSummaryInTheRoomItHas_AndOnlyTheFirstReply()
	{
		var host = Render(Waiting(1, "Revisá el PR", "Sí", "No"), 2, 1);

		var summary = host.ByText("Revisá el PR").Single();
		Assert.Multiple(() =>
		{
			Assert.That(summary.Flag("fillLines"), Is.True, "as many lines as fit, clipped where the room ends");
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

	[Test]
	public async Task TheIcon_IsBundledWithTheIntegration_AndNeedsNoRegistryToBeSkipped()
	{
		var withoutRegistry = await AssistWidgetIcons.ResolveAsync(null, CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(_icon, Is.Not.Null, "Icons/widget/assist.svg is embedded and served");
			Assert.That(withoutRegistry, Is.Null);
		});
	}

	[TestCase(1, 1)]
	[TestCase(2, 1)]
	[TestCase(2, 2)]
	[TestCase(4, 2)]
	public void Avatar_DrawsTheLunaticAssistIcon_NotALetter(int columns, int rows)
	{
		var host = Render(Waiting(1, "Revisá el PR", "Sí"), columns, rows);

		var images = AvatarImages(host);
		Assert.Multiple(() =>
		{
			Assert.That(images, Has.Count.EqualTo(1));
			Assert.That(JsonSerializer.Serialize(images[0].Property("source")), Does.Contain(_icon!.ResourceId));
			Assert.That(Texts(host), Has.None.Contains("AvatarLetter"));
			Assert.That(host.ByText("L"), Is.Empty);
		});
	}

	[TestCase(1, 1)]
	[TestCase(2, 2)]
	public void Avatar_WithoutTheIcon_KeepsTheRing_AndDrawsNoImage(int columns, int rows)
	{
		var host = Render(Waiting(1, "Revisá el PR", "Sí"), columns, rows, withIcon: false);

		Assert.Multiple(() =>
		{
			Assert.That(host.ByType(UiComponents.Shape).Where(node => node.Id.EndsWith(".ring", StringComparison.Ordinal)).ToList(),
				Has.Count.EqualTo(1));
			Assert.That(host.ByType(UiComponents.Image).Where(node => node.Property("source") is { ValueKind: not JsonValueKind.Null }),
				Is.Empty);
		});
	}

	// Design R3Assist.png: 1x1 and 2x1 put a small badge over the avatar's top right corner.
	[TestCase(1, 1)]
	[TestCase(2, 1)]
	public void Badge_SitsOnTheAvatar_InTheSmallLayouts(int columns, int rows)
	{
		var host = Render(Waiting(2, "Revisá el PR", "Sí"), columns, rows);

		var dot = Badges(host).Single();
		Assert.Multiple(() =>
		{
			Assert.That(HasAncestor(dot, ".avatar"), Is.True, "on the avatar");
			Assert.That(HasAncestor(dot, ".header"), Is.False);
		});
	}

	// Design R3Assist.png: from 2x2 the badge leaves the avatar and ends the header row, level with the title.
	[TestCase(2, 2)]
	[TestCase(3, 2)]
	[TestCase(4, 2)]
	public void Badge_EndsTheHeaderRow_InTheLargeLayouts(int columns, int rows)
	{
		var host = Render(Waiting(2, "Revisá el PR", "Sí"), columns, rows);

		var dot = Badges(host).Single();
		Assert.Multiple(() =>
		{
			Assert.That(HasAncestor(dot, ".header"), Is.True, "in the header row");
			Assert.That(HasAncestor(dot, ".avatar"), Is.False, "not over the avatar");
		});
	}

	[TestCase(1, 1)]
	[TestCase(2, 1)]
	public void Badge_OnTheAvatar_IsFortyPercentOfItsDiameter(int columns, int rows)
	{
		var host = Render(Waiting(2, "Revisá el PR", "Sí"), columns, rows);

		var frame = host.ByType(UiComponents.Modifier).Single(node => node.Id.EndsWith(".badge", StringComparison.Ordinal))
			.Property(UiComponentProperties.Frame)!.Value;
		Assert.Multiple(() =>
		{
			Assert.That(frame.GetProperty("width").GetProperty("ofParent").GetDouble(), Is.EqualTo(0.4).Within(1e-9));
			Assert.That(frame.GetProperty("height").GetProperty("ofParent").GetDouble(), Is.EqualTo(0.4).Within(1e-9));
		});
	}

	// The count centers itself: a stack's Align never shrinks a text run, which fills the cross axis and draws from its start.
	[TestCase(1, 1)]
	[TestCase(2, 1)]
	[TestCase(2, 2)]
	public void Badge_CentersTheCountInItsOwnBox(int columns, int rows)
	{
		var host = Render(Waiting(7, "Revisá el PR", "Sí"), columns, rows);

		var count = host.ByType(UiComponents.Text).Single(node => node.Id.EndsWith(".count", StringComparison.Ordinal));
		Assert.That(count.Text(UiComponentProperties.Align), Is.EqualTo(UiComponentAlignments.Center));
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

	private UiTestHost Render(AssistDeck deck, int columns, int rows, TimeZoneInfo? zone = null, bool withIcon = true)
	{
		var state = new UiState<AssistWidgetState>(AssistWidgetStateResolver.Resolve(deck, zone ?? TimeZoneInfo.Utc));
		var icon = new UiState<UiResource?>(withIcon ? _icon : null);
		var host = UiTestHost.Render(
			AssistWidgetView.Build(state, Reply, UiWidgetSafeArea.DefaultCornerRadius, icon),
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

	private static List<UiTestNode> AvatarImages(UiTestHost host)
	{
		return [.. host.ByType(UiComponents.Image).Where(node => node.Id.EndsWith(".avatarIcon", StringComparison.Ordinal))];
	}

	private static bool HasAncestor(UiTestNode node, string idSuffix)
	{
		for (var parent = node.Parent; parent is not null; parent = parent.Parent)
		{
			if (parent.Id.EndsWith(idSuffix, StringComparison.Ordinal))
			{
				return true;
			}
		}

		return false;
	}

	private static List<UiTestNode> Badges(UiTestHost host)
	{
		return [.. host.ByType(UiComponents.Shape).Where(node => node.Id.EndsWith(".badgeDot", StringComparison.Ordinal))];
	}
}
