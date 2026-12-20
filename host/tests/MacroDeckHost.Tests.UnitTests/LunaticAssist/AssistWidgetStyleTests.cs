using System.Text.Json;
using System.Text.Json.Nodes;
using MacroDeck.Sdk.Ui;
using MacroDeck.Sdk.Widgets;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Config;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Nodes;
using MacroDeck.Ui.Model.Resources;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Testing;
using MacroDeck.Ui.Widgets;
using MacroDeckHost.Integrations.Ui;
using MacroDeckHost.Integrations.LunaticAssist;
using MacroDeckHost.Integrations.LunaticAssist.Actions;
using MacroDeckHost.Integrations.LunaticAssist.Models;
using MacroDeckHost.Integrations.LunaticAssist.Widgets;
using MacroDeckHost.LunaticDesign;

namespace MacroDeckHost.Tests.UnitTests.LunaticAssist;

// The two bigger-text styles of the Assist widget and the shared Appearance section. "current" is the default, so a
// widget saved before the styles existed draws exactly what it drew.
[TestFixture]
internal sealed class AssistWidgetStyleTests
{
	private const string Summary = "Revisá el PR de la rama nueva";

	private static readonly UiResource _icon = new() { ResourceId = "res-assist" };

	// ---- reading the data -------------------------------------------------------------------------------------

	[TestCase("{}", AssistWidgetStyle.Current)]
	[TestCase("""{"style":"current"}""", AssistWidgetStyle.Current)]
	[TestCase("""{"style":"largeText"}""", AssistWidgetStyle.LargeText)]
	[TestCase("""{"style":"autoFit"}""", AssistWidgetStyle.AutoFit)]
	[TestCase("""{"style":"somethingNew"}""", AssistWidgetStyle.Current)]
	[TestCase("""{"style":""}""", AssistWidgetStyle.Current)]
	[TestCase("""{"style":3}""", AssistWidgetStyle.Current)]
	[TestCase("""{"style":null}""", AssistWidgetStyle.Current)]
	[TestCase("[]", AssistWidgetStyle.Current)]
	public void Style_IsReadTolerantly_AndDefaultsToCurrent(string json, AssistWidgetStyle expected)
	{
		Assert.That(AssistWidgetLook.Parse(Data(json)).Style, Is.EqualTo(expected));
	}

	[Test]
	public void Look_ReadsTheAppearanceValues()
	{
		var look = AssistWidgetLook.Parse(Data("""
			{"style":"autoFit","backgroundColor":"rgb(255, 0, 0)","labelColor":"#00ff00","iconColor":"#0000ff",
			 "label":"  Mi Assist ","fontFaceId":"mono","fontSize":150}
			"""));

		Assert.Multiple(() =>
		{
			Assert.That(look.BackgroundColor, Is.EqualTo("#ff0000"));
			Assert.That(look.LabelColor, Is.EqualTo("#00ff00"));
			Assert.That(look.IconColor, Is.EqualTo("#0000ff"));
			Assert.That(look.Label, Is.EqualTo("Mi Assist"));
			Assert.That(look.FontFaceId, Is.EqualTo("mono"));
			Assert.That(look.FontScale, Is.EqualTo(1.5).Within(1e-9));
		});
	}

	[Test]
	public void Look_WithNothingStored_ChangesNothing()
	{
		var look = AssistWidgetLook.Parse(Data("{}"));

		Assert.Multiple(() =>
		{
			Assert.That(look, Is.EqualTo(AssistWidgetLook.Default));
			Assert.That(look.BackgroundColor, Is.Null);
			Assert.That(look.Label, Is.Null);
			Assert.That(look.Ink, Is.Null);
			Assert.That(look.FontScale, Is.EqualTo(1));
		});
	}

	[TestCase("""{"backgroundColor":"transparent"}""", "transparent")]
	[TestCase("""{"backgroundColor":"nonsense"}""", null)]
	[TestCase("""{"backgroundColor":""}""", null)]
	[TestCase("""{"label":"   "}""", null)]
	public void Look_IgnoresWhatItCannotUse(string json, string? background)
	{
		var look = AssistWidgetLook.Parse(Data(json));

		Assert.Multiple(() =>
		{
			Assert.That(look.BackgroundColor, Is.EqualTo(background));
			Assert.That(look.Label, Is.Null);
		});
	}

	[TestCase(100.0, 1.0)]
	[TestCase(10.0, 0.5)]
	[TestCase(900.0, 3.0)]
	[TestCase(0.0, 1.0)]
	[TestCase(-5.0, 1.0)]
	public void FontSize_IsAPercentOfTheStyleSize_Clamped(double percent, double scale)
	{
		Assert.That(LunaticWidgetText.FontScale(percent), Is.EqualTo(scale).Within(1e-9));
		Assert.That(LunaticWidgetText.FontScale(null), Is.EqualTo(1));
	}

	[Test]
	public void Scale_ScalesTheBasisAndTheCapTogether_AndLeavesOneAlone()
	{
		var length = UiLength.Capped(0.1, 20);

		var scaled = LunaticWidgetText.Scale(length, 1.5);

		Assert.Multiple(() =>
		{
			Assert.That(LunaticWidgetText.Scale(length, 1), Is.SameAs(length));
			Assert.That(scaled.Basis, Is.EqualTo(0.15).Within(1e-9));
			Assert.That(scaled.MaxOfCell!.Value * UiLength.Cell, Is.EqualTo(30).Within(1e-9));
		});
	}

	[TestCase("#ffffff", "dark")]
	[TestCase("#fde68a", "dark")]
	[TestCase("#000000", "light")]
	[TestCase("#1e3a8a", "light")]
	[TestCase("transparent", null)]
	[TestCase("#ffffff10", null)]
	[TestCase(null, null)]
	public void Ink_IsReadableOnTheBackground(string? background, string? tone)
	{
		var expected = tone switch { "dark" => LunaticPalette.OnBrand, "light" => LunaticPalette.Ink, _ => null };

		Assert.That(LunaticWidgetText.InkOn(background), Is.EqualTo(expected));
	}

	// ---- current: the tree of before --------------------------------------------------------------------------

	[TestCase(1, 1)]
	[TestCase(2, 1)]
	[TestCase(2, 2)]
	[TestCase(4, 2)]
	public void Current_WithNothingStored_DrawsExactlyTheTreeOfBefore(int columns, int rows)
	{
		var deck = Waiting(2, Summary, "Sí", "No");

		var before = Dump(Render(deck, columns, rows, null));
		var withEmptyData = Dump(Render(deck, columns, rows, "{}"));
		var withCurrent = Dump(Render(deck, columns, rows, """{"style":"current"}"""));

		Assert.Multiple(() =>
		{
			Assert.That(withEmptyData, Is.EqualTo(before));
			Assert.That(withCurrent, Is.EqualTo(before));
			Assert.That(before, Does.Not.Contain("\"color\":\"#").And.Not.Contain("tint").And.Not.Contain("fontFace"));
			Assert.That(before, Does.Not.Contain("assistBackground"));
		});
	}

	[Test]
	public void Current_KeepsTheTwelvePixelMessage()
	{
		var host = Render(Waiting(1, Summary, "Sí"), 3, 2, null);

		Assert.That(Px(host.ByText(Summary).Single(), "size"), Is.EqualTo(12).Within(1e-9));
	}

	// ---- largeText (A) ----------------------------------------------------------------------------------------

	[Test]
	public void LargeText_DrawsTheMessageAtTwentyPixels_InAtMostThreeLines()
	{
		var host = Render(Waiting(1, Summary, "Sí", "No"), 3, 2, Style("largeText"));

		var message = host.ByText(Summary).Single();
		Assert.Multiple(() =>
		{
			Assert.That(Px(message, "size"), Is.EqualTo(20).Within(1e-9));
			Assert.That(message.Number("maxLines"), Is.GreaterThanOrEqualTo(8), "only a fallback now");
			Assert.That(message.Flag("fillLines"), Is.True, "as many lines as the box around it has room for");
		});
	}

	[Test]
	public void LargeText_HasASmallHeader_AvatarStateWordAndBadge()
	{
		var host = Render(Waiting(2, Summary, "Sí", "No"), 3, 2, Style("largeText"));

		var avatar = host.ByType(UiComponents.Modifier).Single(node => node.Id.EndsWith(".avatar", StringComparison.Ordinal));
		var word = host.ByType(UiComponents.Text).Single(node => node.Id.EndsWith(".state", StringComparison.Ordinal));
		var badge = host.ByType(UiComponents.Shape).Single(node => node.Id.EndsWith(".badgeDot", StringComparison.Ordinal));
		Assert.Multiple(() =>
		{
			Assert.That(Px(avatar.Property(UiComponentProperties.Frame)!.Value.GetProperty("width")), Is.EqualTo(24).Within(1e-9));
			Assert.That(Px(word, "size"), Is.EqualTo(14).Within(1e-9));
			Assert.That(word.Property("text")?.GetRawText(), Does.Contain("Waiting"));
			Assert.That(HasAncestor(badge, ".header"), Is.True);
			Assert.That(host.ByText("2"), Is.Not.Empty);
		});
	}

	[Test]
	public void LargeText_ShowsTwoRepliesOnFortyPixelButtons_WithSixteenPixelText()
	{
		var host = Render(Waiting(1, Summary, "Sí", "No"), 3, 2, Style("largeText"));

		var buttons = host.ByType(UiComponents.Button);
		var labels = buttons.Select(button => button.Children.Single(child => child.Type == UiComponents.Text)).ToList();
		Assert.Multiple(() =>
		{
			Assert.That(labels.Select(label => label.Text("text")), Is.EqualTo(new[] { "Sí", "No" }));
			Assert.That(labels.Select(label => Px(label, "size")), Is.All.EqualTo(16).Within(1e-9));
			Assert.That(buttons.Select(ButtonHeight), Is.All.EqualTo(40).Within(1e-9));
		});
	}

	[Test]
	public void LargeText_WithMoreThanTwoReplies_AddsAMoreButton_AndShowsOnlyTwo()
	{
		var host = Render(Waiting(1, Summary, "Sí", "No", "Después"), 3, 2, Style("largeText"));

		var buttons = host.ByType(UiComponents.Button);
		Assert.Multiple(() =>
		{
			Assert.That(buttons, Has.Count.EqualTo(3));
			Assert.That(Label(buttons[0]), Is.EqualTo("Sí"));
			Assert.That(Label(buttons[1]), Is.EqualTo("No"));
			Assert.That(Label(buttons[2]), Does.Contain("MoreReplies"));
			Assert.That(host.ByText("Después"), Is.Empty);
		});
	}

	[Test]
	public void LargeText_WithTwoRepliesOrFewer_HasNoMoreButton()
	{
		var two = Render(Waiting(1, Summary, "Sí", "No"), 3, 2, Style("largeText"));
		var one = Render(Waiting(1, Summary, "Sí"), 3, 2, Style("largeText"));

		Assert.Multiple(() =>
		{
			Assert.That(two.ByType(UiComponents.Button), Has.Count.EqualTo(2));
			Assert.That(one.ByType(UiComponents.Button), Has.Count.EqualTo(1));
		});
	}

	[Test]
	public void LargeText_TheReplyButtonStillSendsTheReply()
	{
		var sent = new List<string>();
		var host = Render(Waiting(1, Summary, "Sí", "No"), 3, 2, Style("largeText"), sent);

		host.ByType(UiComponents.Button)[1].Raise(UiComponentEvents.Press);

		Assert.That(sent, Is.EqualTo(new[] { "No" }));
	}

	[Test]
	public void LargeText_Idle_OffersNoReplies_LikeCurrent()
	{
		var host = Render(new AssistDeck(AssistState.Idle, 0, Last("Listo", ["Sí", "No"])), 3, 2, Style("largeText"));

		Assert.That(host.ByType(UiComponents.Button), Is.Empty);
	}

	// ---- autoFit (B) ------------------------------------------------------------------------------------------

	[Test]
	public void AutoFit_ShowsOnlyTheMessage_GrowingFromSixteenToThirtyTwoPixels()
	{
		var host = Render(Waiting(1, Summary, "Sí", "No"), 3, 2, Style("autoFit"));

		var message = host.ByText(Summary).Single();
		Assert.Multiple(() =>
		{
			Assert.That(Px(message, "size"), Is.EqualTo(32).Within(1e-9), "grows up to");
			Assert.That(Px(message, "minSize"), Is.EqualTo(16).Within(1e-9), "shrinks down to");
			Assert.That(message.Flag("wrap"), Is.True, "a long question wraps instead of ellipsizing at one line");
			Assert.That(message.Flag("fillLines"), Is.True);
			Assert.That(message.Number("maxLines"), Is.GreaterThan(3), "the fallback for a client that ignores fillLines");
			Assert.That(host.ByType(UiComponents.Text).Where(node => node.Id.EndsWith(".state", StringComparison.Ordinal)), Is.Empty,
				"no state word: the avatar glyph carries the state");
		});
	}

	[Test]
	public void AutoFit_ShowsUpToTwoButtonsOfFortyPixels()
	{
		var host = Render(Waiting(1, Summary, "Sí", "No", "Después"), 3, 2, Style("autoFit"));

		var buttons = host.ByType(UiComponents.Button);
		Assert.Multiple(() =>
		{
			Assert.That(buttons.Select(Label), Is.EqualTo(new[] { "Sí", "No" }));
			Assert.That(buttons.Select(ButtonHeight), Is.All.EqualTo(40).Within(1e-9));
		});
	}

	[Test]
	public void AutoFit_PutsASmallBadgeOnTheAvatar_AtTheTop()
	{
		var host = Render(Waiting(3, Summary, "Sí"), 3, 2, Style("autoFit"));

		var dot = host.ByType(UiComponents.Shape).Single(node => node.Id.EndsWith(".badgeDot", StringComparison.Ordinal));
		Assert.Multiple(() =>
		{
			Assert.That(HasAncestor(dot, ".avatar"), Is.True);
			Assert.That(host.ByText("3"), Is.Not.Empty);
		});
	}

	// ---- the small sizes of the new styles --------------------------------------------------------------------

	[TestCase("largeText")]
	[TestCase("autoFit")]
	public void Small_RaisesTheNameAndTheBadgeToSixteenPixels(string style)
	{
		var host = Render(Waiting(2, Summary, "Sí"), 1, 1, Style(style));

		var name = host.ByType(UiComponents.Text).Single(node => node.Id.EndsWith(".name", StringComparison.Ordinal));
		var count = host.ByType(UiComponents.Text).Single(node => node.Id.EndsWith(".count", StringComparison.Ordinal));
		Assert.Multiple(() =>
		{
			Assert.That(Px(name, "size"), Is.EqualTo(16).Within(1e-9));
			Assert.That(Px(count, "size"), Is.EqualTo(16).Within(1e-9));
			Assert.That(host.ByType(UiComponents.Button), Is.Empty);
		});
	}

	[TestCase("largeText")]
	[TestCase("autoFit")]
	public void Wide_RaisesTheBodyToSixteenPixels_AndKeepsOneReply(string style)
	{
		var host = Render(Waiting(2, Summary, "Sí", "No"), 2, 1, Style(style));

		var body = host.ByText(Summary).Single();
		var count = host.ByType(UiComponents.Text).Single(node => node.Id.EndsWith(".count", StringComparison.Ordinal));
		Assert.Multiple(() =>
		{
			Assert.That(Px(body, "size"), Is.EqualTo(16).Within(1e-9));
			Assert.That(Px(count, "size"), Is.EqualTo(16).Within(1e-9));
			Assert.That(host.ByType(UiComponents.Button).Select(Label), Is.EqualTo(new[] { "Sí" }));
		});
	}

	// ---- the Appearance values are applied, in every style ----------------------------------------------------

	[TestCase("current", 2, 2)]
	[TestCase("largeText", 3, 2)]
	[TestCase("autoFit", 3, 2)]
	[TestCase("largeText", 1, 1)]
	public void Background_PaintsTheTile(string style, int columns, int rows)
	{
		var host = Render(Waiting(1, Summary, "Sí"), columns, rows, Style(style, ("backgroundColor", "#112233")));

		Assert.That(host.ById(AssistWidgetView.Root + ".assistTile.assistBackground").Text("background"), Is.EqualTo("#112233"));
	}

	[Test]
	public void Background_Transparent_IsPaintedAsTheLiteral()
	{
		var host = Render(Waiting(1, Summary, "Sí"), 2, 2, Style("current", ("backgroundColor", "transparent")));

		Assert.That(host.ById(AssistWidgetView.Root + ".assistTile.assistBackground").Text("background"), Is.EqualTo("transparent"));
	}

	[Test]
	public void WithoutABackground_NothingIsPainted()
	{
		var host = Render(Waiting(1, Summary, "Sí"), 2, 2, Style("largeText"));

		Assert.That(host.FindById(AssistWidgetView.Root + ".assistTile"), Is.Null);
	}

	[TestCase("current", 2, 2)]
	[TestCase("largeText", 3, 2)]
	[TestCase("autoFit", 3, 2)]
	public void LabelColor_ColorsTheText(string style, int columns, int rows)
	{
		var host = Render(Waiting(1, Summary, "Sí"), columns, rows, Style(style, ("labelColor", "#ff8800")));

		var texts = host.ByType(UiComponents.Text)
			.Where(node => node.Id.EndsWith(".message", StringComparison.Ordinal)
				|| node.Id.EndsWith(".title", StringComparison.Ordinal)
				|| node.Id.EndsWith(".state", StringComparison.Ordinal))
			.ToList();
		Assert.Multiple(() =>
		{
			Assert.That(texts, Is.Not.Empty);
			Assert.That(texts.Select(node => node.Text("color")), Is.All.EqualTo("#ff8800"));
		});
	}

	[Test]
	public void LabelColor_WinsOverTheInkChosenForTheBackground()
	{
		var host = Render(Waiting(1, Summary, "Sí"), 3, 2,
			Style("largeText", ("backgroundColor", "#ffffff"), ("labelColor", "#ff8800")));

		Assert.That(host.ByText(Summary).Single().Text("color"), Is.EqualTo("#ff8800"));
	}

	[TestCase("#ffffff", "dark")]
	[TestCase("#101820", "light")]
	public void WithoutALabelColor_TheTextTakesAReadableInkOnTheBackground(string background, string tone)
	{
		var expected = tone == "dark" ? LunaticPalette.OnBrand : LunaticPalette.Ink;

		var host = Render(Waiting(1, Summary, "Sí"), 3, 2, Style("largeText", ("backgroundColor", background)));

		Assert.That(host.ByText(Summary).Single().Text("color"), Is.EqualTo(expected));
	}

	[TestCase("current", 2, 2, 12.0, 18.0)]
	[TestCase("largeText", 3, 2, 20.0, 30.0)]
	[TestCase("autoFit", 3, 2, 32.0, 48.0)]
	public void FontSize_IsAPercentOfTheStyleMessageSize(string style, int columns, int rows, double basePx, double scaledPx)
	{
		var plain = Render(Waiting(1, Summary, "Sí"), columns, rows, Style(style));
		var bigger = Render(Waiting(1, Summary, "Sí"), columns, rows, Style(style, ("fontSize", 150)));

		Assert.Multiple(() =>
		{
			Assert.That(Px(plain.ByText(Summary).Single(), "size"), Is.EqualTo(basePx).Within(1e-9));
			Assert.That(Px(bigger.ByText(Summary).Single(), "size"), Is.EqualTo(scaledPx).Within(1e-9));
		});
	}

	[Test]
	public void FontSize_ScalesTheOtherSizesInProportion()
	{
		var plain = Render(Waiting(1, Summary, "Sí", "No"), 3, 2, Style("largeText"));
		var bigger = Render(Waiting(1, Summary, "Sí", "No"), 3, 2, Style("largeText", ("fontSize", 200)));

		double Word(UiTestHost host) => Px(host.ByType(UiComponents.Text).Single(node => node.Id.EndsWith(".state", StringComparison.Ordinal)), "size");
		double Reply(UiTestHost host) => Px(host.ByType(UiComponents.Button)[0].Children.Single(child => child.Type == UiComponents.Text), "size");

		Assert.Multiple(() =>
		{
			Assert.That(Word(bigger), Is.EqualTo(Word(plain) * 2).Within(1e-9));
			Assert.That(Reply(bigger), Is.EqualTo(Reply(plain) * 2).Within(1e-9));
		});
	}

	[Test]
	public void FontFace_IsAppliedToTheText()
	{
		var host = Render(Waiting(1, Summary, "Sí"), 3, 2, Style("largeText", ("fontFaceId", "mono")));

		Assert.That(host.ByText(Summary).Single().Text("fontFace"), Is.EqualTo("mono"));
	}

	[TestCase("current", 2, 2, "title")]
	[TestCase("largeText", 3, 2, "state")]
	public void Label_ReplacesTheTitleOrTheStateWord(string style, int columns, int rows, string key)
	{
		var host = Render(Waiting(1, Summary, "Sí"), columns, rows, Style(style, ("label", "Casa")));

		var node = host.ByType(UiComponents.Text).Single(text => text.Id.EndsWith("." + key, StringComparison.Ordinal));
		Assert.Multiple(() =>
		{
			Assert.That(node.Text("text"), Does.Contain("Casa"));
			Assert.That(host.ByType(UiComponents.Text).Select(text => text.Property("text")?.GetRawText() ?? ""),
				Has.None.Contains("Integrations.LunaticAssist.Name"));
		});
	}

	[Test]
	public void Label_ReplacesTheShortNameInTheSmallLayout()
	{
		var host = Render(Waiting(1, Summary, "Sí"), 1, 1, Style("largeText", ("label", "Casa")));

		var name = host.ByType(UiComponents.Text).Single(node => node.Id.EndsWith(".name", StringComparison.Ordinal));
		Assert.That(name.Text("text"), Does.Contain("Casa"));
	}

	[TestCase("current", 2, 2)]
	[TestCase("largeText", 3, 2)]
	[TestCase("autoFit", 3, 2)]
	[TestCase("autoFit", 1, 1)]
	public void IconColor_TintsTheAvatarIcon(string style, int columns, int rows)
	{
		var host = Render(Waiting(1, Summary, "Sí"), columns, rows, Style(style, ("iconColor", "#ff00aa")));

		var images = host.ByType(UiComponents.Image).Where(node => node.Id.EndsWith(".avatarIcon", StringComparison.Ordinal)).ToList();
		Assert.Multiple(() =>
		{
			Assert.That(images, Has.Count.EqualTo(1));
			Assert.That(images[0].Text("tint"), Is.EqualTo("#ff00aa"));
		});
	}

	[Test]
	public void TheStateStaysARingAndAGlyph_WhateverTheAppearance()
	{
		var host = Render(Waiting(1, Summary, "Sí"), 3, 2,
			Style("largeText", ("labelColor", "#ff8800"), ("iconColor", "#ff00aa"), ("backgroundColor", "#112233")));

		var ring = host.ByType(UiComponents.Shape).Single(node => node.Id.EndsWith(".ring", StringComparison.Ordinal));
		var glyph = host.ByType(UiComponents.Icon).Single(node => node.Id.EndsWith(".stateIcon", StringComparison.Ordinal));
		Assert.Multiple(() =>
		{
			Assert.That(ring.Text("strokeColor"), Is.EqualTo(LunaticPalette.Warning));
			Assert.That(glyph.Text(UiComponentProperties.Color), Is.EqualTo(LunaticPalette.Warning));
		});
	}

	// ---- the provider and the editor --------------------------------------------------------------------------

	[Test]
	public async Task TheSession_DrawsTheStoredStyle()
	{
		var provider = new AssistUiProvider(new FakeSource(Waiting(1, Summary, "Sí", "No")));

		await using var session = await provider.CreateSessionAsync(
			WidgetRequest("""{"style":"largeText","labelColor":"#ff8800"}"""), CancellationToken.None);

		var root = Walk(session!.BuildTree().Root).ToList();
		Assert.Multiple(() =>
		{
			Assert.That(root.Select(node => node.Id), Has.Some.EndsWith(".large3"));
			Assert.That(root.Where(node => node.Id.EndsWith(".message", StringComparison.Ordinal))
				.Select(node => Text(node, UiComponentProperties.Color)), Has.Some.EqualTo("#ff8800"));
		});
	}

	[Test]
	public async Task ThePreview_DrawsTheStoredStyleToo()
	{
		var provider = new AssistUiProvider(new FakeSource(AssistDeck.Off));

		await using var session = await provider.CreateSessionAsync(
			WidgetRequest("""{"style":"autoFit","backgroundColor":"#112233"}""", sample: true), CancellationToken.None);

		Assert.That(Walk(session!.BuildTree().Root).Select(node => node.Id), Has.Some.EndsWith(".assistBackground"));
	}

	[Test]
	public async Task TheSession_WithAnUnknownStyle_DrawsCurrent()
	{
		var provider = new AssistUiProvider(new FakeSource(Waiting(1, Summary, "Sí")));

		await using var session = await provider.CreateSessionAsync(
			WidgetRequest("""{"style":"future"}"""), CancellationToken.None);

		Assert.That(Walk(session!.BuildTree().Root).Select(node => node.Id), Has.Some.EndsWith(".large3").And.None.EndsWith(".assistBackground"));
	}

	[TestCase("{}", "current")]
	[TestCase("""{"style":"largeText"}""", "largeText")]
	[TestCase("""{"style":"autoFit"}""", "autoFit")]
	[TestCase("""{"style":"nope"}""", "current")]
	public async Task TheEditor_OffersTheStyleFirst_SeededFromTheData(string json, string selected)
	{
		var tree = await ConfigTree(json);

		var style = tree.Single(node => node.Id == AssistWidgetLook.StyleKey);
		var options = style.Properties[UiConfigProperties.Options].EnumerateArray()
			.Select(option => option.GetProperty("value").GetString()).ToList();
		var order = tree.Select(node => node.Id).ToList();
		Assert.Multiple(() =>
		{
			Assert.That(options, Is.EqualTo(new[] { "current", "largeText", "autoFit" }));
			Assert.That(style.Properties[UiConfigProperties.Value].GetString(), Is.EqualTo(selected));
			Assert.That(order.IndexOf(style.Id), Is.LessThan(order.FindIndex(id => id == "backgroundColor")));
		});
	}

	[Test]
	public async Task TheEditor_OffersTheSharedAppearanceSection()
	{
		var ids = (await ConfigTree("{}")).Select(node => node.Id).ToList();

		Assert.Multiple(() =>
		{
			foreach (var key in new[] { "border", "backgroundColor", "label", "labelColor", "fontFaceId", "fontSize", "iconColor" })
			{
				Assert.That(ids, Has.Member(key), key);
			}
		});
	}

	[Test]
	public async Task TheEditor_AllowsATransparentBackground()
	{
		var tree = await ConfigTree("{}");

		var background = tree.Single(node => node.Id == "backgroundColor");
		Assert.That(background.Properties[UiConfigProperties.AllowTransparent].GetBoolean(), Is.True);
	}

	[Test]
	public async Task TheEditor_SavesTheStyleUnderTheStyleKey()
	{
		var tree = await ConfigTree("{}");

		Assert.That(tree.Select(node => node.Id), Has.Member("style"));
		Assert.That(AssistWidgetLook.StyleKey, Is.EqualTo("style"));
	}

	[TestCase(1, 1)]
	[TestCase(2, 1)]
	[TestCase(2, 2)]
	[TestCase(3, 2)]
	[TestCase(4, 2)]
	public void AWidgetSavedWithoutStyleOrColors_DrawsExactlyAsBefore(int columns, int rows)
	{
		var before = Render(Waiting(1, Summary, "Sí", "No"), columns, rows, null);
		var after = Render(Waiting(1, Summary, "Sí", "No"), columns, rows, "{}");

		Assert.That(after.ByType(UiComponents.Text).Select(node => node.Id + node.Property("size")?.GetRawText() + node.Text("color")),
			Is.EqualTo(before.ByType(UiComponents.Text).Select(node => node.Id + node.Property("size")?.GetRawText() + node.Text("color"))));
		Assert.That(after.ByType(UiComponents.Button).Select(node => node.Id), Is.EqualTo(before.ByType(UiComponents.Button).Select(node => node.Id)));
	}

	[Test]
	public void TheDescriptor_Schema_DeclaresTheStyleAsAString()
	{
		using var schema = JsonDocument.Parse(AssistWidgetType.Descriptor().DataSchema!);

		Assert.That(schema.RootElement.GetProperty("properties").GetProperty("style").GetProperty("type").GetString(),
			Is.EqualTo("string"));
	}

	[Test]
	public void TheDescriptor_DeclaresTheAppearancePropertiesTheWidgetHonors()
	{
		Assert.That(AssistWidgetType.Descriptor().AppearanceProperties, Is.EquivalentTo(new[]
		{
			WidgetAppearanceProperty.BackgroundColor, WidgetAppearanceProperty.Label, WidgetAppearanceProperty.LabelColor,
			WidgetAppearanceProperty.Font, WidgetAppearanceProperty.IconColor
		}));
	}

	// ---- helpers ----------------------------------------------------------------------------------------------

	private static UiTestHost Render(AssistDeck deck, int columns, int rows, string? data, List<string>? sent = null)
	{
		var state = new UiState<AssistWidgetState>(AssistWidgetStateResolver.Resolve(deck, TimeZoneInfo.Utc));
		var icon = new UiState<UiResource?>(_icon);
		var host = UiTestHost.Render(
			data is null
				? AssistWidgetView.Build(state, text => Reply(sent, text), UiWidgetSafeArea.DefaultCornerRadius, icon)
				: AssistWidgetView.Build(state, text => Reply(sent, text), UiWidgetSafeArea.DefaultCornerRadius, icon,
					AssistWidgetLook.Parse(Data(data))),
			new UiSurface { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared });
		host.SetBox(columns, rows);
		return host;
	}

	private static UiEventOutcome Reply(List<string>? sent, string text)
	{
		sent?.Add(text);
		return UiEventOutcome.Accepted;
	}

	private static string Style(string style, params (string Key, object Value)[] more)
	{
		var data = new JsonObject { ["style"] = style };
		foreach (var (key, value) in more)
		{
			data[key] = JsonSerializer.SerializeToNode(value);
		}

		return data.ToJsonString();
	}

	private static JsonElement Data(string json)
	{
		return JsonDocument.Parse(json).RootElement.Clone();
	}

	private static AssistDeck Waiting(int unanswered, string summary, params string[] suggestions)
	{
		return new AssistDeck(AssistState.Waiting, unanswered, Last(summary, suggestions));
	}

	private static AssistLast Last(string summary, IReadOnlyList<string> suggestions)
	{
		return new AssistLast("c-1", summary, summary, suggestions, null);
	}

	// A length in reference pixels, as the tree states it: the cap when there is one, else the basis times a cell.
	private static double Px(UiTestNode node, string key)
	{
		return Px(node.Property(key)!.Value);
	}

	private static double Px(JsonElement length)
	{
		return length.TryGetProperty("maxOfCell", out var cap) ? cap.GetDouble() * UiLength.Cell : length.GetProperty("basis").GetDouble() * UiLength.Cell;
	}

	private static double ButtonHeight(UiTestNode button)
	{
		var frame = button.Parent!.Parent!.Property(UiComponentProperties.Frame)!.Value;
		return Px(frame.GetProperty("height"));
	}

	private static string? Label(UiTestNode button)
	{
		return button.Children.Select(child => child.Text("text") ?? child.Property("text")?.GetRawText()).FirstOrDefault(text => text is not null);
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

	private static string Dump(UiTestHost host)
	{
		static void Write(UiTestNode node, global::System.Text.StringBuilder into)
		{
			into.Append(node.Id).Append('|').Append(node.Type);
			foreach (var key in node.PropertyKeys.Order(StringComparer.Ordinal))
			{
				into.Append('|').Append(key).Append('=').Append(node.Property(key)?.GetRawText());
			}

			into.AppendLine();
			foreach (var child in node.Children)
			{
				Write(child, into);
			}
		}

		var builder = new global::System.Text.StringBuilder();
		Write(host.Root, builder);
		return builder.ToString();
	}

	private static IEnumerable<UiNode> Walk(UiNode node)
	{
		return new[] { node }.Concat(node.Children.SelectMany(Walk)).Concat(node.Fallback is null ? [] : Walk(node.Fallback));
	}

	private static string? Text(UiNode node, string key)
	{
		return node.Properties.TryGetValue(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
	}

	private static async Task<List<UiNode>> ConfigTree(string json)
	{
		var provider = new AssistUiProvider(new FakeSource(AssistDeck.Off));
		await using var session = await provider.CreateSessionAsync(ConfigRequest(Data(json)), CancellationToken.None);
		return [.. Walk(session!.BuildTree().Root)];
	}

	private static UiSessionRequest WidgetRequest(string json, bool sample = false)
	{
		var attributes = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
		{
			[UiWidgetSurfaceAttributes.WidgetType] = JsonSerializer.SerializeToElement(AssistWidgetType.QualifiedId),
			[UiWidgetSurfaceAttributes.Data] = Data(json)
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

	private static UiSessionRequest ConfigRequest(JsonElement data)
	{
		return new UiSessionRequest
		{
			UiModelVersion = 1,
			Surface = new UiSurface
			{
				Kind = UiSurfaceKinds.Config,
				SessionMode = UiSessionModes.Exclusive,
				Attributes = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
				{
					[UiConfigSurfaceAttributes.EntryPoint] = JsonSerializer.SerializeToElement(UiConfigEntryPoints.WidgetConfig),
					[UiConfigSurfaceAttributes.WidgetType] = JsonSerializer.SerializeToElement(AssistWidgetType.QualifiedId),
					[UiConfigSurfaceAttributes.WidgetData] = data
				}
			}
		};
	}

	private sealed class FakeSource(AssistDeck deck) : IAssistDeckSource
	{
		public AssistDeck Current { get; set; } = deck;

		public event EventHandler? Changed
		{
			add { }
			remove { }
		}

		public Task<AssistSendOutcome> SendAsync(string conversationId, string text, CancellationToken cancellationToken)
		{
			return Task.FromResult(AssistSendOutcome.Sent);
		}
	}
}
