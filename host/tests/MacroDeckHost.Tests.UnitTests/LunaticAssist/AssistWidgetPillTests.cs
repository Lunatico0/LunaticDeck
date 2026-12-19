using System.Text.Json;
using System.Text.Json.Nodes;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Config;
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

// The colors of the reply pills: a dark fill with white text unless the user chooses others, and a warning in the
// widget's configuration when the chosen pair is hard to read.
[TestFixture]
internal sealed class AssistWidgetPillTests
{
	private static readonly UiResource _icon = new() { ResourceId = "res-assist" };

	[Test]
	public void WithoutAChoice_ThePillIsTheDefaultFill_WithTheDefaultInk()
	{
		var host = Render("{}");

		var (fill, ink) = PillColors(host);
		Assert.Multiple(() =>
		{
			Assert.That(fill, Is.EqualTo(LunaticPalette.PillFill));
			Assert.That(ink, Is.EqualTo(LunaticPalette.PillInk));
			Assert.That(AssistWidgetLook.Default.PillFillColor, Is.EqualTo(LunaticPalette.PillFill));
			Assert.That(AssistWidgetLook.Default.PillInkColor, Is.EqualTo(LunaticPalette.PillInk));
		});
	}

	// The web client draws a blurred dark shadow under any text inside a button unless the run says shadow is off.
	[Test]
	public void ThePillLabels_HaveNoShadow()
	{
		var host = Render("{}");

		var labels = host.ByType(UiComponents.Button).Select(button => button.Children.Single(child => child.Type == UiComponents.Text)).ToList();
		Assert.That(labels, Is.Not.Empty);
		Assert.That(labels.Select(label => label.Property(UiComponentProperties.Shadow)?.GetRawText()), Has.All.EqualTo("false"));
	}

	[Test]
	public void TheDefaultPair_IsReadable()
	{
		Assert.That(LunaticContrast.IsReadable(LunaticPalette.PillInk, LunaticPalette.PillFill), Is.True);
	}

	[Test]
	public void AChosenFillAndInk_ArePaintedOnEveryPill()
	{
		var host = Render("""{"pillFill":"#7c3aed","pillInk":"rgb(255, 255, 0)"}""");

		var (fill, ink) = PillColors(host);
		Assert.Multiple(() =>
		{
			Assert.That(fill, Is.EqualTo("#7c3aed"));
			Assert.That(ink, Is.EqualTo("#ffff00"));
		});
	}

	[TestCase("""{"pillFill":"nonsense"}""")]
	[TestCase("""{"pillFill":"","pillInk":""}""")]
	[TestCase("""{"pillFill":3,"pillInk":null}""")]
	public void AValueItCannotUse_IsTheDefault(string json)
	{
		var (fill, ink) = PillColors(Render(json));

		Assert.Multiple(() =>
		{
			Assert.That(fill, Is.EqualTo(LunaticPalette.PillFill));
			Assert.That(ink, Is.EqualTo(LunaticPalette.PillInk));
		});
	}

	[Test]
	public void TheConfiguration_OffersBothColors_AndNoWarningByDefault()
	{
		var host = UiTestHost.Render(AssistWidgetConfigView.Build(Data("{}")));

		Assert.Multiple(() =>
		{
			Assert.That(host.FindById(AssistWidgetLook.PillFillKey), Is.Not.Null);
			Assert.That(host.FindById(AssistWidgetLook.PillInkKey), Is.Not.Null);
			Assert.That(host.ByType(UiConfigPrimitives.Banner), Is.Empty);
		});
	}

	[Test]
	public void ALowContrastChoice_ShowsAWarning_ThatGoesAwayWhenItIsFixed()
	{
		var host = UiTestHost.Render(AssistWidgetConfigView.Build(Data("{}")));

		host.ById(AssistWidgetLook.PillFillKey).Change(LunaticPalette.Brand);
		host.ById(AssistWidgetLook.PillInkKey).Change("#ffffff");
		var shown = host.ByType(UiConfigPrimitives.Banner);

		host.ById(AssistWidgetLook.PillInkKey).Change(LunaticPalette.OnBrand);

		Assert.Multiple(() =>
		{
			Assert.That(shown, Has.Count.EqualTo(1));
			Assert.That(shown[0].Text(UiConfigProperties.Severity), Is.EqualTo("warning"));
			Assert.That(host.ByType(UiConfigPrimitives.Banner), Is.Empty);
		});
	}

	[Test]
	public void AStoredLowContrastPair_ShowsTheWarningFromTheStart()
	{
		var host = UiTestHost.Render(AssistWidgetConfigView.Build(Data("""{"pillFill":"#14b8a6","pillInk":"#ffffff"}""")));

		Assert.That(host.ByType(UiConfigPrimitives.Banner), Has.Count.EqualTo(1));
	}

	// ---- helpers ----------------------------------------------------------------------------------------------

	private static (string? Fill, string? Ink) PillColors(UiTestHost host)
	{
		var buttons = host.ByType(UiComponents.Button);
		Assert.That(buttons, Is.Not.Empty);
		var pills = buttons.Select(button => button.Parent!.Children.Single(node => node.Id.EndsWith("Pill", StringComparison.Ordinal)).Text("color")).Distinct().ToList();
		var inks = buttons.Select(button => button.Children.Single(child => child.Type == UiComponents.Text).Text("color")).Distinct().ToList();
		Assert.Multiple(() =>
		{
			Assert.That(pills, Has.Count.EqualTo(1));
			Assert.That(inks, Has.Count.EqualTo(1));
		});
		return (pills[0], inks[0]);
	}

	private static UiTestHost Render(string json)
	{
		var deck = new AssistDeck(AssistState.Waiting, 1,
			new AssistLast("c-1", "Resumen", "Resumen", ["Sí", "No"], null, "Titulo"));
		var state = new UiState<AssistWidgetState>(AssistWidgetStateResolver.Resolve(deck, TimeZoneInfo.Utc));
		var data = JsonNode.Parse(json)!.AsObject();
		data["style"] = "current";
		var host = UiTestHost.Render(
			AssistWidgetView.Build(state, _ => UiEventOutcome.Accepted, UiWidgetSafeArea.DefaultCornerRadius,
				new UiState<UiResource?>(_icon), AssistWidgetLook.Parse(Data(data.ToJsonString()))),
			new UiSurface { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared });
		host.SetBox(4, 2);
		return host;
	}

	private static JsonElement Data(string json)
	{
		return JsonDocument.Parse(json).RootElement.Clone();
	}
}
