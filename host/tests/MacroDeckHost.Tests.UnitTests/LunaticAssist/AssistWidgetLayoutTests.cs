using System.Text.Json;
using System.Text.Json.Nodes;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Resources;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Testing;
using MacroDeck.Ui.Widgets;
using MacroDeckHost.Integrations.LunaticAssist.Models;
using MacroDeckHost.Integrations.LunaticAssist.Widgets;
using MacroDeckHost.LunaticDesign;

namespace MacroDeckHost.Tests.UnitTests.LunaticAssist;

// The redesign of the large layouts: the conversation title next to the icon, the replies as pills fixed to the
// bottom edge of the tile, and the message taking the space between.
[TestFixture]
internal sealed class AssistWidgetLayoutTests
{
	private const string Summary = "La sección quedó terminada, solo hay cuatro decisiones por tomar.";
	private const string Title = "VelaGo Help";

	private static readonly UiResource _icon = new() { ResourceId = "res-assist" };

	// ---- the title --------------------------------------------------------------------------------------------

	[TestCase("current", 2, 2, "title")]
	[TestCase("current", 4, 2, "title")]
	[TestCase("largeText", 3, 2, "state")]
	[TestCase("autoFit", 3, 2, "title")]
	[TestCase("autoFit", 4, 2, "title")]
	public void TheConversationTitle_SitsNextToTheIcon_InEveryStyle(string style, int columns, int rows, string key)
	{
		var host = Render(Waiting(Title), columns, rows, style);

		var node = Header(host, key);
		Assert.Multiple(() =>
		{
			Assert.That(node.Text("text"), Is.EqualTo(Title));
			Assert.That(node.Number("maxLines"), Is.EqualTo(1), "one line, clipped");
			Assert.That(node.Text(UiComponentProperties.Weight), Is.EqualTo(UiComponentTextWeights.Bold));
			Assert.That(HasAncestorOrSibling(node, "avatar"), Is.True, "in the row of the avatar");
			Assert.That(host.ByType(UiComponents.Text).Select(text => text.Property("text")?.GetRawText() ?? string.Empty),
				Has.None.Contains("Integrations.LunaticAssist.Name"));
		});
	}

	[TestCase("current", 2, 2, "title")]
	[TestCase("largeText", 3, 2, "state")]
	public void WithoutATitle_TheFixedTextStays(string style, int columns, int rows, string key)
	{
		foreach (var title in new string?[] { null, "", "   " })
		{
			var host = Render(Waiting(title), columns, rows, style);

			var node = Header(host, key);
			Assert.That(node.Property("text")?.GetRawText(), Does.Contain(style == "current" ? "Integrations.LunaticAssist.Name" : "Waiting"),
				$"title {title ?? "null"}");
			Assert.That(node.Text(UiComponentProperties.Weight), Is.EqualTo(UiComponentTextWeights.SemiBold));
		}
	}

	[Test]
	public void WithoutATitle_AutoFitKeepsTheAvatarAlone_NoGap()
	{
		var host = Render(Waiting(null), 3, 2, "autoFit");

		var top = host.ByType(UiComponents.Stack).Single(node => node.Id.EndsWith(".top", StringComparison.Ordinal));
		Assert.Multiple(() =>
		{
			Assert.That(host.ByType(UiComponents.Text).Where(node => node.Id.EndsWith(".title", StringComparison.Ordinal)), Is.Empty);
			Assert.That(top.Children, Has.Count.EqualTo(1));
		});
	}

	[TestCase("current", 2, 2, "title")]
	[TestCase("largeText", 3, 2, "state")]
	[TestCase("autoFit", 3, 2, "title")]
	public void TheLabelOfTheOptions_WinsOverTheTitle(string style, int columns, int rows, string key)
	{
		var host = Render(Waiting(Title), columns, rows, style, ("label", "Casa"));

		var node = Header(host, key);
		Assert.That(node.Text("text"), Does.Contain("Casa").And.Not.Contain(Title));
	}

	[Test]
	public void TheTitle_FollowsTheDeck_WithoutRebuildingTheTree()
	{
		var state = new UiState<AssistWidgetState>(AssistWidgetStateResolver.Resolve(Waiting(null), TimeZoneInfo.Utc));
		var host = UiTestHost.Render(AssistWidgetView.Build(state, _ => UiEventOutcome.Accepted, 22, new UiState<UiResource?>(_icon)),
			new UiSurface { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared });
		host.SetBox(2, 2);

		state.Value = AssistWidgetStateResolver.Resolve(Waiting(Title), TimeZoneInfo.Utc);

		Assert.That(Header(host, "title").Text("text"), Is.EqualTo(Title));
	}

	// ---- the replies at the bottom ----------------------------------------------------------------------------

	[TestCase("current", 2, 2, "large2")]
	[TestCase("current", 4, 2, "large4")]
	[TestCase("largeText", 2, 2, "large2")]
	[TestCase("largeText", 4, 2, "large4")]
	[TestCase("autoFit", 2, 2, "large2")]
	[TestCase("autoFit", 4, 2, "large4")]
	public void TheRepliesAreTheLastRowOfAStackThatFillsTheTile_AndTheMessageTakesTheMiddle(string style, int columns, int rows, string key)
	{
		var host = Render(Waiting(Title, "Todas las recomendadas", "Subí los cambios"), columns, rows, style);

		var stack = host.ByType(UiComponents.Stack).Single(node => node.Id.EndsWith("." + key, StringComparison.Ordinal));
		var message = host.ByText(Summary).Single();
		Assert.Multiple(() =>
		{
			Assert.That(stack.Children[^1].Id, Does.EndWith(".replies"));
			// The web client sizes a text by its width only, so a Fill on the text itself never pushes the replies down:
			// the container around the message takes the free height.
			Assert.That(message.Parent!.Type, Is.EqualTo(UiComponents.Stack));
			Assert.That(message.Parent!.Flag("fill"), Is.True, "the box around the message takes the space between header and replies");
			Assert.That(message.Parent!.Parent, Is.SameAs(stack));
			Assert.That(host.ByType(UiComponents.Button), Has.Count.EqualTo(2));
		});
	}

	// ---- the message fills its room ---------------------------------------------------------------------------

	// The web client counts how many lines fit in the box around the message and clips there with an ellipsis, so the
	// message asks for that instead of a fixed number of lines. The fixed number stays only as a fallback for a client
	// that does not know the property.
	[TestCase("current", 2, 1)]
	[TestCase("current", 2, 2)]
	[TestCase("current", 4, 2)]
	[TestCase("largeText", 2, 2)]
	[TestCase("largeText", 3, 2)]
	[TestCase("largeText", 4, 4)]
	[TestCase("autoFit", 2, 2)]
	[TestCase("autoFit", 4, 2)]
	public void TheMessage_AsksToFillTheRoomOfItsBox_WithAndWithoutRepliesAndDots(string style, int columns, int rows)
	{
		foreach (var deck in new[]
		{
			Waiting(Title, "Sí", "No"),
			Waiting(Title),
			new AssistDeck(AssistState.Waiting, 1, new AssistLast("c-1", Summary, Summary, [], null, Title),
				[Recent("c-1", Summary, "Sí"), Recent("c-2", "otro", "No")])
		})
		{
			var host = Render(deck, columns, rows, style);

			var message = host.ByType(UiComponents.Text).Single(node => node.Id.EndsWith(".message", StringComparison.Ordinal));
			Assert.Multiple(() =>
			{
				Assert.That(message.Property("fillLines")?.GetRawText(), Is.EqualTo("true"), $"{style} {columns}x{rows}");
				Assert.That(message.Parent!.Flag("fill"), Is.True, "the box around it takes the space between the header and the rows below");
				Assert.That(message.Parent!.Children, Has.Count.EqualTo(1));
				Assert.That(message.Number("maxLines"), Is.GreaterThanOrEqualTo(8), "a high fallback, not the count of lines");
			});
		}
	}

	[Test]
	public void OnlyTheMessage_AsksToFillTheRoom()
	{
		var host = Render(Waiting(Title, "Sí", "No"), 4, 2, "current");

		var others = host.ByType(UiComponents.Text).Where(node => !node.Id.EndsWith(".message", StringComparison.Ordinal));
		Assert.That(others.Select(node => node.HasProperty("fillLines")), Has.All.False);
	}

	// ---- the pill buttons -------------------------------------------------------------------------------------

	[TestCase("current", 2, 2)]
	[TestCase("current", 4, 2)]
	[TestCase("current", 2, 1)]
	[TestCase("largeText", 4, 2)]
	[TestCase("autoFit", 4, 2)]
	public void EveryReply_IsAPill_FilledWithThePillColor_OverATransparentButton(string style, int columns, int rows)
	{
		var host = Render(Waiting(Title, "Sí", "No"), columns, rows, style);

		var buttons = host.ByType(UiComponents.Button);
		Assert.That(buttons, Is.Not.Empty);
		foreach (var button in buttons)
		{
			var pill = button.Parent!.Children.Single(node => node.Id.EndsWith("Pill", StringComparison.Ordinal));
			var label = button.Children.Single(child => child.Type == UiComponents.Text);
			Assert.Multiple(() =>
			{
				Assert.That(pill.Type, Is.EqualTo(UiComponents.Shape));
				Assert.That(pill.Text("shape"), Is.EqualTo(UiComponentShapes.Capsule), "round by its own height, never by a huge radius");
				Assert.That(pill.Text("color"), Is.EqualTo(LunaticPalette.PillFill));
				Assert.That(button.Parent.Children[0], Is.SameAs(pill), "painted behind the button");
				Assert.That(button.Text("background"), Is.EqualTo("transparent"));
				Assert.That(label.Text("color"), Is.EqualTo(LunaticPalette.PillInk));
				Assert.That(label.Number("maxLines"), Is.EqualTo(2));
			});
		}
	}

	[Test]
	public void ThePill_StillSendsTheReply()
	{
		var sent = new List<string>();
		var host = Render(Waiting(Title, "Sí", "No"), 4, 2, "current", sent: sent);

		host.ByType(UiComponents.Button)[1].Raise(UiComponentEvents.Press);

		Assert.That(sent, Is.EqualTo(new[] { "No" }));
	}

	// The row has a fixed height, so a capsule can never be drawn over a tall box.
	[TestCase("current", 4, 2)]
	[TestCase("current", 2, 2)]
	[TestCase("current", 4, 4)]
	[TestCase("largeText", 4, 2)]
	[TestCase("largeText", 4, 4)]
	[TestCase("autoFit", 2, 2)]
	[TestCase("autoFit", 4, 4)]
	public void TheButtonHeight_DoesNotDependOnTheTile(string style, int columns, int rows)
	{
		var host = Render(Waiting(Title, "Todas las recomendadas", "Subí los cambios"), columns, rows, style);

		foreach (var button in host.ByType(UiComponents.Button))
		{
			var frame = button.Parent!.Parent!.Property(UiComponentProperties.Frame)!.Value;
			Assert.Multiple(() =>
			{
				Assert.That(frame.TryGetProperty("height", out var height), Is.True, "a fixed height, not a minimum");
				Assert.That(Px(frame.GetProperty("height")), Is.EqualTo(40).Within(1e-9));
			});
		}
	}

	[Test]
	public void TheLabelOnTheFill_HasTheContrastWcagAaAsksForText()
	{
		Assert.That(Contrast(LunaticPalette.PillInk, LunaticPalette.PillFill), Is.GreaterThanOrEqualTo(4.5), "WCAG AA for text");
	}

	// ---- helpers ----------------------------------------------------------------------------------------------

	private static UiTestNode Header(UiTestHost host, string key)
	{
		return host.ByType(UiComponents.Text).Single(node => node.Id.EndsWith("." + key, StringComparison.Ordinal));
	}

	// The node's row holds the avatar: the node or one of its ancestors has a child whose id ends with the name.
	private static bool HasAncestorOrSibling(UiTestNode node, string name)
	{
		for (var parent = node.Parent; parent is not null; parent = parent.Parent)
		{
			if (parent.Children.Any(child => child.Id.EndsWith("." + name, StringComparison.Ordinal)))
			{
				return true;
			}
		}

		return false;
	}

	private static UiTestHost Render(AssistDeck deck, int columns, int rows, string style,
		(string Key, object Value)? more = null, List<string>? sent = null)
	{
		var data = new JsonObject { ["style"] = style };
		if (more is { } extra)
		{
			data[extra.Key] = JsonSerializer.SerializeToNode(extra.Value);
		}

		var state = new UiState<AssistWidgetState>(AssistWidgetStateResolver.Resolve(deck, TimeZoneInfo.Utc));
		var look = AssistWidgetLook.Parse(JsonDocument.Parse(data.ToJsonString()).RootElement.Clone());
		var host = UiTestHost.Render(
			AssistWidgetView.Build(state, text =>
			{
				sent?.Add(text);
				return UiEventOutcome.Accepted;
			}, UiWidgetSafeArea.DefaultCornerRadius, new UiState<UiResource?>(_icon), look),
			new UiSurface { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared });
		host.SetBox(columns, rows);
		return host;
	}

	private static AssistLast Recent(string id, string summary, string suggestion)
	{
		return new AssistLast(id, summary, summary, [suggestion], null, Title);
	}

	private static AssistDeck Waiting(string? title, params string[] suggestions)
	{
		return new AssistDeck(AssistState.Waiting, 1, new AssistLast("c-1", Summary, Summary, suggestions, null, title));
	}

	private static double Contrast(string foreground, string background)
	{
		static double Luminance(string hex)
		{
			static double Channel(int value)
			{
				var c = value / 255.0;
				return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
			}

			return (0.2126 * Channel(Convert.ToInt32(hex.Substring(1, 2), 16)))
				+ (0.7152 * Channel(Convert.ToInt32(hex.Substring(3, 2), 16)))
				+ (0.0722 * Channel(Convert.ToInt32(hex.Substring(5, 2), 16)));
		}

		var (light, dark) = (Luminance(foreground), Luminance(background));
		if (light < dark)
		{
			(light, dark) = (dark, light);
		}

		return (light + 0.05) / (dark + 0.05);
	}

	private static double Px(JsonElement length)
	{
		return length.TryGetProperty("maxOfCell", out var cap) ? cap.GetDouble() * UiLength.Cell : length.GetProperty("basis").GetDouble() * UiLength.Cell;
	}
}
