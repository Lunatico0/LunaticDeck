using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MacroDeck.Sdk.Ui;
using MacroDeck.Sdk.Widgets;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Config;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Nodes;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Testing;
using MacroDeck.Ui.Widgets;
using MacroDeckHost.Integrations.LunaticBattery.Models;
using MacroDeckHost.Integrations.LunaticBattery.Protocol;
using MacroDeckHost.Integrations.LunaticBattery.Widgets;
using MacroDeckHost.LunaticDesign;

namespace MacroDeckHost.Tests.UnitTests.LunaticBattery;

// The three drawing styles of the Battery widget and the shared Appearance section. "current" is the default, so a
// widget saved before the styles existed draws exactly what it drew.
[TestFixture]
internal sealed class BatteryWidgetStyleTests
{
	private const string Widget = "Integrations.LunaticBattery.Widget.";

	// ---- reading the data -------------------------------------------------------------------------------------

	[TestCase("{}", BatteryWidgetStyle.Current)]
	[TestCase("""{"style":"current"}""", BatteryWidgetStyle.Current)]
	[TestCase("""{"style":"bigNumbers"}""", BatteryWidgetStyle.BigNumbers)]
	[TestCase("""{"style":"barList"}""", BatteryWidgetStyle.BarList)]
	[TestCase("""{"style":"singleRing"}""", BatteryWidgetStyle.SingleRing)]
	[TestCase("""{"style":"somethingNew"}""", BatteryWidgetStyle.Current)]
	[TestCase("""{"style":""}""", BatteryWidgetStyle.Current)]
	[TestCase("""{"style":3}""", BatteryWidgetStyle.Current)]
	[TestCase("""{"style":null}""", BatteryWidgetStyle.Current)]
	[TestCase("[]", BatteryWidgetStyle.Current)]
	public void Style_IsReadTolerantly_AndDefaultsToCurrent(string json, BatteryWidgetStyle expected)
	{
		Assert.That(BatteryWidgetLook.Parse(Data(json)).Style, Is.EqualTo(expected));
	}

	[TestCase("{}", BatteryWidgetSort.Pinned)]
	[TestCase("""{"sort":"pinned"}""", BatteryWidgetSort.Pinned)]
	[TestCase("""{"sort":"lowest"}""", BatteryWidgetSort.Lowest)]
	[TestCase("""{"sort":"nope"}""", BatteryWidgetSort.Pinned)]
	[TestCase("""{"sort":7}""", BatteryWidgetSort.Pinned)]
	public void Sort_IsReadTolerantly_AndDefaultsToPinned(string json, BatteryWidgetSort expected)
	{
		Assert.That(BatteryWidgetLook.Parse(Data(json)).Sort, Is.EqualTo(expected));
	}

	[TestCase("{}", true)]
	[TestCase("""{"showName":true}""", true)]
	[TestCase("""{"showName":false}""", false)]
	[TestCase("""{"showName":"no"}""", true)]
	[TestCase("""{"showName":null}""", true)]
	public void ShowName_IsReadTolerantly_AndDefaultsToTrue(string json, bool expected)
	{
		Assert.That(BatteryWidgetLook.Parse(Data(json)).ShowName, Is.EqualTo(expected));
	}

	[TestCase("{}", null)]
	[TestCase("""{"deviceId":"mouse-1"}""", "mouse-1")]
	[TestCase("""{"deviceId":""}""", null)]
	[TestCase("""{"deviceId":"   "}""", null)]
	[TestCase("""{"deviceId":4}""", null)]
	public void DeviceId_IsReadTolerantly_AndEmptyMeansAutomatic(string json, string? expected)
	{
		Assert.That(BatteryWidgetLook.Parse(Data(json)).DeviceId, Is.EqualTo(expected));
	}

	[Test]
	public void Look_ReadsTheAppearanceValues()
	{
		var look = BatteryWidgetLook.Parse(Data("""
			{"style":"barList","backgroundColor":"rgb(255, 0, 0)","labelColor":"#00ff00","iconColor":"#0000ff80",
			 "accentColor":"#ff00ff","label":"  Mis baterias ","fontFaceId":"mono","fontSize":150}
			"""));

		Assert.Multiple(() =>
		{
			Assert.That(look.BackgroundColor, Is.EqualTo("#ff0000"));
			Assert.That(look.LabelColor, Is.EqualTo("#00ff00"));
			Assert.That(look.IconColor, Is.EqualTo("#0000ff"), "the tint of an image has no alpha");
			Assert.That(look.AccentColor, Is.EqualTo("#ff00ff"));
			Assert.That(look.Label, Is.EqualTo("Mis baterias"));
			Assert.That(look.FontFaceId, Is.EqualTo("mono"));
			Assert.That(look.FontScale, Is.EqualTo(1.5).Within(1e-9));
		});
	}

	[Test]
	public void Look_WithNothingStored_ChangesNothing()
	{
		var look = BatteryWidgetLook.Parse(Data("{}"));

		Assert.Multiple(() =>
		{
			Assert.That(look, Is.EqualTo(BatteryWidgetLook.Default));
			Assert.That(look.BackgroundColor, Is.Null);
			Assert.That(look.Label, Is.Null);
			Assert.That(look.Ink, Is.Null);
			Assert.That(look.FontScale, Is.EqualTo(1));
		});
	}

	[TestCase("""{"backgroundColor":"transparent"}""", "transparent")]
	[TestCase("""{"backgroundColor":"nonsense"}""", null)]
	[TestCase("""{"label":"   "}""", null)]
	public void Look_IgnoresWhatItCannotUse(string json, string? background)
	{
		var look = BatteryWidgetLook.Parse(Data(json));

		Assert.Multiple(() =>
		{
			Assert.That(look.BackgroundColor, Is.EqualTo(background));
			Assert.That(look.Label, Is.Null);
		});
	}

	[Test]
	public void Ink_IsTheUsersColor_ElseOneThatReadsOnTheirBackground()
	{
		Assert.Multiple(() =>
		{
			Assert.That(BatteryWidgetLook.Parse(Data("""{"labelColor":"#123456","backgroundColor":"#ffffff"}""")).Ink, Is.EqualTo("#123456"));
			Assert.That(BatteryWidgetLook.Parse(Data("""{"backgroundColor":"#ffffff"}""")).Ink, Is.EqualTo(LunaticPalette.OnBrand));
			Assert.That(BatteryWidgetLook.Parse(Data("""{"backgroundColor":"#000000"}""")).Ink, Is.EqualTo(LunaticPalette.Ink));
			Assert.That(BatteryWidgetLook.Parse(Data("""{"backgroundColor":"transparent"}""")).Ink, Is.Null);
		});
	}

	[Test]
	public void TheSingleRingDevice_OverridesTheDevicesFilter_OnlyForThatStyle()
	{
		var filter = new BatteryWidgetFilter(["a", "b"], 2);

		var ring = BatteryWidgetLook.Parse(Data("""{"style":"singleRing","deviceId":"c"}""")).FilterFor(filter);
		var autoRing = BatteryWidgetLook.Parse(Data("""{"style":"singleRing"}""")).FilterFor(filter);
		var list = BatteryWidgetLook.Parse(Data("""{"style":"barList","deviceId":"c"}""")).FilterFor(filter);

		Assert.Multiple(() =>
		{
			Assert.That(ring.DeviceIds, Is.EqualTo(new[] { "c" }));
			Assert.That(autoRing, Is.EqualTo(filter));
			Assert.That(list, Is.EqualTo(filter));
		});
	}

	// ---- current: the tree of before --------------------------------------------------------------------------

	[TestCase(1, 1)]
	[TestCase(2, 1)]
	[TestCase(4, 1)]
	[TestCase(1, 2)]
	[TestCase(1, 4)]
	[TestCase(2, 2)]
	[TestCase(3, 3)]
	public void Current_WithNothingStored_DrawsExactlyTheTreeOfBefore(int columns, int rows)
	{
		var snapshot = Mixed();

		var before = Dump(Render(snapshot, columns, rows, null));
		var withEmptyData = Dump(Render(snapshot, columns, rows, "{}"));
		var withCurrent = Dump(Render(snapshot, columns, rows, """{"style":"current"}"""));

		Assert.Multiple(() =>
		{
			Assert.That(withEmptyData, Is.EqualTo(before));
			Assert.That(withCurrent, Is.EqualTo(before));
			Assert.That(before, Does.Not.Contain("fontFace").And.Not.Contain("batteryBackground").And.Not.Contain("LowWord"));
		});
	}

	[Test]
	public void Current_KeepsTheTwelvePixelPercent_AndTheEightSegmentRing()
	{
		var host = Render(Snapshot(50, 60), 2, 1, null);

		Assert.Multiple(() =>
		{
			Assert.That(Px(PercentNode(host, 0), "size"), Is.EqualTo(12).Within(1e-9));
			Assert.That(Rings(host), Is.EqualTo(new[] { 0, 1 }));
			Assert.That(host.ByType(UiComponents.Shape).Count(node => node.Id.Contains("seg", StringComparison.Ordinal)), Is.EqualTo(16));
		});
	}

	// ---- bigNumbers (A) ---------------------------------------------------------------------------------------

	[Test]
	public void BigNumbers_DrawsTheBigPercent_WithALegibleNameBelow()
	{
		var host = Render(Snapshot(80, 60, 40, 20), 2, 2, Style("bigNumbers"));

		var percent = PercentNode(host, 0);
		var name = Node(host, "p0name");
		Assert.Multiple(() =>
		{
			Assert.That(Px(percent, "size"), Is.EqualTo(36).Within(1e-9));
			Assert.That(name.Text("text"), Is.EqualTo("D0"));
			Assert.That(Percents(host), Is.EqualTo(new[] { "80", "60", "40", "20" }));
			Assert.That(Px(name, "size"), Is.GreaterThanOrEqualTo(16), "as legible as the Assist text");
			Assert.That(Px(name, "size"), Is.LessThan(Px(percent, "size")));
			Assert.That(name.Number("maxLines"), Is.EqualTo(1), "one line, clipped");
		});
	}

	[Test]
	public void BigNumbers_PutsTheDevicesInTwoColumns()
	{
		var host = Render(Snapshot(80, 60, 40, 20), 2, 2, Style("bigNumbers"));

		var rows = host.ByType(UiComponents.Stack).Where(node => node.Id.EndsWith(".bigRow0", StringComparison.Ordinal) || node.Id.EndsWith(".bigRow1", StringComparison.Ordinal)).ToList();
		var first = rows.Single(row => row.Id.EndsWith(".bigRow0", StringComparison.Ordinal));
		Assert.Multiple(() =>
		{
			Assert.That(rows, Has.Count.EqualTo(2));
			Assert.That(first.Children.SelectMany(Flatten).Select(node => node.Id).Count(id => id.EndsWith(".p0percent", StringComparison.Ordinal) || id.EndsWith(".p1percent", StringComparison.Ordinal)), Is.EqualTo(2));
			Assert.That(first.Children.SelectMany(Flatten).Any(node => node.Id.EndsWith(".p2percent", StringComparison.Ordinal)), Is.False);
		});
	}

	[Test]
	public void BigNumbers_ALowDevice_IsRedAndSaysBaja()
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("a", "A", 8, level: "Low", lit: 1), BatteryJson.Device("b", "B", 70)))!;

		var host = Render(snapshot, 2, 2, Style("bigNumbers"));

		var low = host.ByType(UiComponents.Text).Where(node => node.Id.EndsWith(".p0low", StringComparison.Ordinal)).ToList();
		Assert.Multiple(() =>
		{
			Assert.That(PercentNode(host, 0).Text("color"), Is.EqualTo(LunaticPalette.Danger));
			Assert.That(PercentNode(host, 1).Text("color"), Is.EqualTo(LunaticPalette.Ink));
			Assert.That(low, Has.Count.EqualTo(1));
			Assert.That(low[0].Property("text")?.GetRawText(), Does.Contain(Widget + "LowWord"));
			Assert.That(low[0].Text("color"), Is.EqualTo(LunaticPalette.Danger));
			Assert.That(host.ByType(UiComponents.Text).Any(node => node.Id.EndsWith(".p1low", StringComparison.Ordinal)), Is.False);
		});
	}

	[Test]
	public void BigNumbers_ShowNameFalse_DrawsNoName()
	{
		var host = Render(Snapshot(80, 60), 2, 2, Style("bigNumbers", ("showName", false)));

		Assert.Multiple(() =>
		{
			Assert.That(host.ByType(UiComponents.Text).Any(node => node.Id.EndsWith("name", StringComparison.Ordinal)), Is.False);
			Assert.That(Percents(host), Is.EqualTo(new[] { "80", "60" }));
		});
	}

	[Test]
	public void BigNumbers_MoreThanFit_ShowsPlusN()
	{
		var host = Render(Snapshot(90, 10, 50, 30, 70), 2, 2, Style("bigNumbers"));

		Assert.Multiple(() =>
		{
			Assert.That(Percents(host), Has.Count.EqualTo(3));
			Assert.That(host.ByText(Widget + "More").Count + host.ByType(UiComponents.Text).Count(node => node.Id.EndsWith(".more", StringComparison.Ordinal)), Is.GreaterThan(0));
		});
	}

	[Test]
	public void BigNumbers_ALabel_IsATitleAboveTheGrid_AndNoLabelDrawsNone()
	{
		var withLabel = Render(Snapshot(80), 2, 2, Style("bigNumbers", ("label", "Escritorio")));
		var without = Render(Snapshot(80), 2, 2, Style("bigNumbers"));

		Assert.Multiple(() =>
		{
			Assert.That(Node(withLabel, "title").Text("text"), Is.EqualTo("Escritorio"));
			Assert.That(without.ByType(UiComponents.Text).Any(node => node.Id.EndsWith(".title", StringComparison.Ordinal)), Is.False);
		});
	}

	// ---- barList (B) ------------------------------------------------------------------------------------------

	[Test]
	public void BarList_OneRowPerDevice_NameAndPercentAtFourteen_WithABarBelow()
	{
		var host = Render(Snapshot(80, 60, 40), 2, 2, Style("barList"));

		Assert.Multiple(() =>
		{
			Assert.That(Px(Node(host, "p0name"), "size"), Is.EqualTo(14).Within(1e-9));
			Assert.That(Px(PercentNode(host, 0), "size"), Is.EqualTo(14).Within(1e-9));
			Assert.That(Node(host, "p0name").Text("text"), Is.EqualTo("D0"));
			Assert.That(Percents(host), Is.EqualTo(new[] { "80", "60", "40" }));
			Assert.That(Bar(host, 0).Number("end"), Is.EqualTo(0.8).Within(1e-9));
			Assert.That(Bar(host, 2).Number("end"), Is.EqualTo(0.4).Within(1e-9));
			Assert.That(Bar(host, 0).Number("start"), Is.EqualTo(0));
		});
	}

	// The column of the percent keeps room for "100%" at its size, so a long name gives way, never the number.
	[Test]
	public void BarList_ThePercent_HasAColumnWideEnoughForFourCharacters_AndTheNameYields()
	{
		var host = Render(Snapshot(80, 100), 2, 2, Style("barList"));

		foreach (var position in new[] { 0, 1 })
		{
			var percent = PercentNode(host, position);
			var column = percent.Parent!;
			var width = Px(column.Property(UiComponentProperties.Frame)!.Value.GetProperty("width"));
			Assert.Multiple(() =>
			{
				Assert.That(column.Id, Does.EndWith($".p{position}percentColumn"));
				Assert.That(width, Is.GreaterThanOrEqualTo(4 * Px(percent, "size") * 0.65), "room for 100%");
				Assert.That(percent.Text("align"), Is.EqualTo(UiComponentAlignments.End));
				Assert.That(Node(host, $"p{position}who").Flag("fill"), Is.True, "the name side takes what is left");
			});
		}
	}

	[Test]
	public void BarList_ThePercentColumn_GrowsWithTheFontSize()
	{
		var normal = PercentNode(Render(Snapshot(80), 2, 2, Style("barList")), 0).Parent!;
		var big = PercentNode(Render(Snapshot(80), 2, 2, Style("barList", ("fontSize", 150))), 0).Parent!;

		Assert.That(Px(big.Property(UiComponentProperties.Frame)!.Value.GetProperty("width")),
			Is.EqualTo(Px(normal.Property(UiComponentProperties.Frame)!.Value.GetProperty("width")) * 1.5).Within(1e-9));
	}

	[TestCase(3)]
	[TestCase(4)]
	public void BarList_ScalesToThreeOrFourDevices(int count)
	{
		var host = Render(Snapshot([.. Enumerable.Range(0, count).Select(index => 90 - index * 10)]), 2, 2, Style("barList"));

		Assert.Multiple(() =>
		{
			Assert.That(host.ByType(UiComponents.RangeBar), Has.Count.EqualTo(count));
			Assert.That(Percents(host), Has.Count.EqualTo(count));
			Assert.That(host.ByType(UiComponents.Text).Any(node => node.Id.EndsWith(".more", StringComparison.Ordinal)), Is.False);
		});
	}

	[Test]
	public void BarList_ALowDevice_HasARedBar_AndTheWordBaja()
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("a", "A", 70), BatteryJson.Device("b", "B", 9, level: "Low", lit: 1)))!;

		var host = Render(snapshot, 2, 2, Style("barList"));

		var low = host.ByType(UiComponents.Text).Where(node => node.Id.EndsWith(".p1low", StringComparison.Ordinal)).ToList();
		Assert.Multiple(() =>
		{
			Assert.That(Bar(host, 1).Text("endColor"), Is.EqualTo(LunaticPalette.Danger));
			Assert.That(Bar(host, 0).Text("endColor"), Is.EqualTo(LunaticPalette.Success));
			Assert.That(PercentNode(host, 1).Text("color"), Is.EqualTo(LunaticPalette.Danger));
			Assert.That(low, Has.Count.EqualTo(1));
			Assert.That(low[0].Property("text")?.GetRawText(), Does.Contain(Widget + "LowWord"));
			Assert.That(host.ByType(UiComponents.Text).Any(node => node.Id.EndsWith(".p0low", StringComparison.Ordinal)), Is.False);
		});
	}

	[Test]
	public void BarList_Charging_ColorsTheBarInfo_AndUnknownHasNoBarFill()
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("a", "A", 40, level: "Charging", lit: 4, charge: "Charging"),
			BatteryJson.Device("b", "B", null, level: "Unknown", lit: 0)))!;

		var host = Render(snapshot, 2, 2, Style("barList", ("accentColor", "#ff00ff")));

		Assert.Multiple(() =>
		{
			Assert.That(Bar(host, 0).Text("endColor"), Is.EqualTo(LunaticPalette.Info), "charging stays by rule, whatever the accent");
			Assert.That(Bar(host, 1).Number("end"), Is.EqualTo(0));
			Assert.That(PercentNode(host, 1).Property("text")?.GetRawText(), Does.Contain(Widget + "NoPercent"));
		});
	}

	[Test]
	public void BarList_SortPinned_KeepsTheDisplayOrder_SortLowestPutsTheLowestFirst()
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("a", "A", 90, pinned: true), BatteryJson.Device("b", "B", 50), BatteryJson.Device("c", "C", 10),
			BatteryJson.Device("u", "U", null, level: "Unknown", lit: 0)))!;

		var pinned = Names(Render(snapshot, 2, 2, Style("barList", ("sort", "pinned"))));
		var lowest = Names(Render(snapshot, 2, 2, Style("barList", ("sort", "lowest"))));

		Assert.Multiple(() =>
		{
			Assert.That(pinned, Is.EqualTo(new[] { "A", "B", "C", "U" }));
			Assert.That(lowest, Is.EqualTo(new[] { "C", "B", "A", "U" }), "no reading goes last");
		});
	}

	[Test]
	public void BarList_ALabel_IsATitleAboveTheList()
	{
		var host = Render(Snapshot(80, 60), 2, 2, Style("barList", ("label", "PC")));

		Assert.That(Node(host, "title").Text("text"), Is.EqualTo("PC"));
	}

	// ---- singleRing (C) ---------------------------------------------------------------------------------------

	[Test]
	public void SingleRing_OneByOne_DrawsASixtyFourPixelRing_WithATwentyPixelNumber()
	{
		var host = Render(Snapshot(80, 30), 1, 1, Style("singleRing"));

		var ring = Node(host, "p0ring");
		var frame = ring.Property(UiComponentProperties.Frame)!.Value;
		Assert.Multiple(() =>
		{
			Assert.That(Rings(host), Is.EqualTo(new[] { 0 }));
			Assert.That(Px(frame.GetProperty("width")), Is.EqualTo(64).Within(1e-9));
			Assert.That(Px(PercentNode(host, 0), "size"), Is.EqualTo(20).Within(1e-9));
			Assert.That(Node(host, "p0name").Text("text"), Is.EqualTo("D1"), "no choice: the lowest");
			Assert.That(Percents(host), Is.EqualTo(new[] { "30" }));
		});
	}

	[Test]
	public void SingleRing_InABiggerCell_DrawsABiggerRing()
	{
		var small = Render(Snapshot(80), 1, 1, Style("singleRing"));
		var big = Render(Snapshot(80), 3, 3, Style("singleRing"));

		Assert.Multiple(() =>
		{
			Assert.That(RingPx(big), Is.GreaterThan(RingPx(small)));
			Assert.That(Px(PercentNode(big, 0), "size"), Is.GreaterThan(Px(PercentNode(small, 0), "size")));
			Assert.That(Rings(big), Is.EqualTo(new[] { 0 }));
		});
	}

	[Test]
	public void SingleRing_TheChosenDevice_IsTheOneDrawn()
	{
		var snapshot = Mixed();
		var state = new UiState<BatteryWidgetState>(BatteryWidgetStateResolver.Resolve(snapshot, BatteryWidgetLook.Parse(Data(Style("singleRing", ("deviceId", "e")))).FilterFor(BatteryWidgetFilter.None)));

		var host = UiTestHost.Render(BatteryWidgetView.Build(state, UiWidgetSafeArea.DefaultCornerRadius,
				BatteryWidgetLook.Parse(Data(Style("singleRing", ("deviceId", "e"))))),
			new UiSurface { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared });
		host.SetBox(1, 1);

		Assert.Multiple(() =>
		{
			Assert.That(Node(host, "p0name").Text("text"), Is.EqualTo("E"));
			Assert.That(Percents(host), Is.EqualTo(new[] { "55" }));
		});
	}

	[Test]
	public async Task SingleRing_AChosenDeviceThatIsGone_SaysThereAreNoDevices()
	{
		var source = new BatteryWidgetConfigTests.FakeSource(Snapshot(50, 60));

		await using var session = await new BatteryUiProvider(source).CreateSessionAsync(
			BatteryWidgetConfigTests.WidgetRequest(Data("""{"style":"singleRing","deviceId":"gone"}""")), CancellationToken.None);

		var nodes = BatteryWidgetConfigTests.Walk(session!.BuildTree().Root).ToList();
		Assert.Multiple(() =>
		{
			Assert.That(nodes.Select(node => node.Id), Has.None.Contains("p0ring"));
			Assert.That(string.Join("\n", nodes.SelectMany(node => node.Properties.Values.Select(value => value.GetRawText()))),
				Does.Contain(Widget + "NoDevices"));
		});
	}

	[Test]
	public async Task SingleRing_TheSessionDrawsTheChosenDevice_EvenWhenItIsNotThePrimary()
	{
		var source = new BatteryWidgetConfigTests.FakeSource(Snapshot(50, 20, 90));

		await using var session = await new BatteryUiProvider(source).CreateSessionAsync(
			BatteryWidgetConfigTests.WidgetRequest(Data("""{"style":"singleRing","deviceId":"d2"}""")), CancellationToken.None);

		var text = string.Join("\n", BatteryWidgetConfigTests.Walk(session!.BuildTree().Root)
			.SelectMany(node => node.Properties.Values.Select(value => value.GetRawText())));
		Assert.That(text, Does.Contain("D2").And.Not.Contain("D1").And.Not.Contain("D0"));
	}

	[Test]
	public void SingleRing_ALowDevice_HasARedRing_AndTheWordBaja()
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(BatteryJson.Device("a", "A", 8, level: "Low", lit: 1)))!;

		var host = Render(snapshot, 1, 1, Style("singleRing"));

		Assert.Multiple(() =>
		{
			Assert.That(Segment(host, 0, 0).Text("color"), Is.EqualTo(LunaticPalette.Danger));
			Assert.That(Segment(host, 0, 1).Text("color"), Is.EqualTo(LunaticPalette.ControlEdge));
			Assert.That(PercentNode(host, 0).Text("color"), Is.EqualTo(LunaticPalette.Danger));
			Assert.That(Node(host, "p0low").Property("text")?.GetRawText(), Does.Contain(Widget + "LowWord"));
		});
	}

	[Test]
	public void SingleRing_ALabel_ReplacesTheDeviceName()
	{
		var host = Render(Snapshot(80), 1, 1, Style("singleRing", ("label", "Mi mouse")));

		Assert.That(Node(host, "p0name").Text("text"), Is.EqualTo("Mi mouse"));
	}

	[Test]
	public void SingleRing_NoDevices_SaysSo()
	{
		var host = Render(Snapshot(), 1, 1, Style("singleRing"));

		Assert.Multiple(() =>
		{
			Assert.That(Rings(host), Is.Empty);
			Assert.That(host.ByType(UiComponents.Text).Select(node => node.Property("text")?.GetRawText()), Has.Some.Contains(Widget + "NoDevices"));
		});
	}

	// ---- appearance, in every style ---------------------------------------------------------------------------

	[TestCase("current", 2, 1)]
	[TestCase("bigNumbers", 2, 2)]
	[TestCase("barList", 2, 2)]
	[TestCase("singleRing", 1, 1)]
	public void Background_IsPaintedBehindTheLayout_AndTransparentPaintsNothingOpaque(string style, int columns, int rows)
	{
		var painted = Render(Snapshot(50), columns, rows, Style(style, ("backgroundColor", "#112233")));
		var none = Render(Snapshot(50), columns, rows, Style(style));
		var transparent = Render(Snapshot(50), columns, rows, Style(style, ("backgroundColor", "transparent")));

		Assert.Multiple(() =>
		{
			Assert.That(Node(painted, "batteryBackground").Text("background"), Is.EqualTo("#112233"));
			Assert.That(none.ByType(UiComponents.Stack).Any(node => node.Id.EndsWith(".batteryBackground", StringComparison.Ordinal)), Is.False);
			Assert.That(Node(transparent, "batteryBackground").Text("background"), Is.EqualTo("transparent"));
		});
	}

	[TestCase("current", 2, 1)]
	[TestCase("bigNumbers", 2, 2)]
	[TestCase("barList", 2, 2)]
	[TestCase("singleRing", 1, 1)]
	public void TheLayoutStillPicksItsVariantByTheTileSize_WithABackground(string style, int columns, int rows)
	{
		var host = Render(Snapshot(50, 60), columns, rows, Style(style, ("backgroundColor", "#112233")));

		Assert.That(Percents(host), Is.Not.Empty);
	}

	[TestCase("current", 2, 1)]
	[TestCase("bigNumbers", 2, 2)]
	[TestCase("barList", 2, 2)]
	[TestCase("singleRing", 1, 1)]
	public void TheInk_IsTheLabelColor_ElseReadableOnTheBackground_ButLowStaysRed(string style, int columns, int rows)
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("a", "A", 8, level: "Low", lit: 1), BatteryJson.Device("b", "B", 70)))!;

		var light = Render(snapshot, columns, rows, Style(style, ("backgroundColor", "#ffffff")));
		var chosen = Render(snapshot, columns, rows, Style(style, ("backgroundColor", "#ffffff"), ("labelColor", "#336699")));
		var onlyLow = style == "singleRing";

		Assert.Multiple(() =>
		{
			Assert.That(PercentNode(light, 0).Text("color"), Is.EqualTo(LunaticPalette.Danger));
			Assert.That(PercentNode(chosen, 0).Text("color"), Is.EqualTo(LunaticPalette.Danger));
			if (!onlyLow)
			{
				Assert.That(PercentNode(light, 1).Text("color"), Is.EqualTo(LunaticPalette.OnBrand));
				Assert.That(PercentNode(chosen, 1).Text("color"), Is.EqualTo("#336699"));
			}
		});
	}

	[TestCase("current", 2, 1, 12.0)]
	[TestCase("bigNumbers", 2, 2, 36.0)]
	[TestCase("barList", 2, 2, 14.0)]
	[TestCase("singleRing", 1, 1, 20.0)]
	public void FontSize_ScalesTheBaseAndTheCapTogether(string style, int columns, int rows, double basePx)
	{
		var normal = PercentNode(Render(Snapshot(50, 60), columns, rows, Style(style)), 0);
		var big = PercentNode(Render(Snapshot(50, 60), columns, rows, Style(style, ("fontSize", 150))), 0);
		var small = PercentNode(Render(Snapshot(50, 60), columns, rows, Style(style, ("fontSize", 50))), 0);

		var length = big.Property("size")!.Value;
		var normalLength = normal.Property("size")!.Value;
		Assert.Multiple(() =>
		{
			Assert.That(Px(normal, "size"), Is.EqualTo(basePx).Within(1e-9));
			Assert.That(Px(big, "size"), Is.EqualTo(basePx * 1.5).Within(1e-9), "the cap");
			Assert.That(Px(small, "size"), Is.EqualTo(basePx * 0.5).Within(1e-9));
			Assert.That(length.GetProperty("basis").GetDouble(), Is.EqualTo(normalLength.GetProperty("basis").GetDouble() * 1.5).Within(1e-9), "the basis");
		});
	}

	[TestCase("current", 2, 1)]
	[TestCase("bigNumbers", 2, 2)]
	[TestCase("barList", 2, 2)]
	[TestCase("singleRing", 1, 1)]
	public void TheFontFace_ReachesEveryText(string style, int columns, int rows)
	{
		var host = Render(Snapshot(50, 60), columns, rows, Style(style, ("fontFaceId", "mono")));

		var texts = host.ByType(UiComponents.Text).ToList();
		Assert.Multiple(() =>
		{
			Assert.That(texts, Is.Not.Empty);
			Assert.That(texts.Select(node => node.Text("fontFace")), Is.All.EqualTo("mono"));
		});
	}

	[TestCase("current", 2, 1)]
	[TestCase("bigNumbers", 2, 2)]
	[TestCase("barList", 2, 2)]
	[TestCase("singleRing", 1, 1)]
	public void TheIconColor_TintsTheDeviceGlyph_ButLowStaysRed(string style, int columns, int rows)
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("a", "A", 8, level: "Low", lit: 1), BatteryJson.Device("b", "B", 70)))!;

		var host = Render(snapshot, columns, rows, Style(style, ("iconColor", "#aa22cc")));

		Assert.Multiple(() =>
		{
			Assert.That(Node(host, "p0kind").Text("color"), Is.EqualTo(LunaticPalette.Danger));
			if (style != "singleRing")
			{
				Assert.That(Node(host, "p1kind").Text("color"), Is.EqualTo("#aa22cc"));
			}
		});
	}

	[Test]
	public void TheAccentColor_ColorsTheRingAndTheBar_ButNotLowOrCharging()
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("a", "A", 90), BatteryJson.Device("b", "B", 50, level: "Medium", lit: 4),
			BatteryJson.Device("c", "C", 8, level: "Low", lit: 1)))!;

		var ring = Render(snapshot, 4, 1, Style("current", ("accentColor", "#ff00ff")));
		var bars = Render(snapshot, 2, 2, Style("barList", ("accentColor", "#ff00ff")));

		Assert.Multiple(() =>
		{
			Assert.That(Segment(ring, 0, 0).Text("color"), Is.EqualTo("#ff00ff"));
			Assert.That(Segment(ring, 1, 0).Text("color"), Is.EqualTo("#ff00ff"));
			Assert.That(Segment(ring, 2, 0).Text("color"), Is.EqualTo(LunaticPalette.Danger));
			Assert.That(Segment(ring, 0, 7).Text("color"), Is.EqualTo(LunaticPalette.ControlEdge), "the unlit segments keep their color");
			Assert.That(Bar(bars, 0).Text("endColor"), Is.EqualTo("#ff00ff"));
			Assert.That(Bar(bars, 2).Text("endColor"), Is.EqualTo(LunaticPalette.Danger));
		});
	}

	// ---- editor -----------------------------------------------------------------------------------------------

	[TestCase("{}", "current")]
	[TestCase("""{"style":"bigNumbers"}""", "bigNumbers")]
	[TestCase("""{"style":"barList"}""", "barList")]
	[TestCase("""{"style":"singleRing"}""", "singleRing")]
	[TestCase("""{"style":"nope"}""", "current")]
	public async Task TheEditor_OffersTheStyleBeforeTheAppearance_SeededFromTheData(string json, string selected)
	{
		var tree = await ConfigTree(json);

		var style = tree.Single(node => node.Id == BatteryWidgetLook.StyleKey);
		var options = style.Properties[UiConfigProperties.Options].EnumerateArray()
			.Select(option => option.GetProperty("value").GetString()).ToList();
		var order = tree.Select(node => node.Id).ToList();
		Assert.Multiple(() =>
		{
			Assert.That(options, Is.EqualTo(new[] { "current", "bigNumbers", "barList", "singleRing" }));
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
			foreach (var key in new[] { "border", "backgroundColor", "label", "labelColor", "accentColor", "fontFaceId", "fontSize", "iconColor" })
			{
				Assert.That(ids, Has.Member(key), key);
			}
		});
	}

	[Test]
	public async Task TheEditor_AllowsATransparentBackground()
	{
		var tree = await ConfigTree("{}");

		Assert.That(tree.Single(node => node.Id == "backgroundColor").Properties[UiConfigProperties.AllowTransparent].GetBoolean(), Is.True);
	}

	[Test]
	public async Task TheEditor_SavesTheOwnOptionsUnderTheirKeys_SeededFromTheData()
	{
		var tree = await ConfigTree("""{"style":"barList","sort":"lowest","deviceId":"kbd-1","showName":false}""");

		var sort = tree.Single(node => node.Id == "sort");
		var device = tree.Single(node => node.Id == "deviceId");
		var showName = tree.Single(node => node.Id == "showName");
		Assert.Multiple(() =>
		{
			Assert.That(sort.Properties[UiConfigProperties.Options].EnumerateArray().Select(option => option.GetProperty("value").GetString()),
				Is.EqualTo(new[] { "pinned", "lowest" }));
			Assert.That(sort.Properties[UiConfigProperties.Value].GetString(), Is.EqualTo("lowest"));
			Assert.That(device.Properties[UiConfigProperties.Value].GetString(), Is.EqualTo("kbd-1"));
			Assert.That(showName.Properties[UiComponentProperties.Value].GetBoolean(), Is.False);
			Assert.That(new[] { BatteryWidgetLook.SortKey, BatteryWidgetLook.DeviceIdKey, BatteryWidgetLook.ShowNameKey },
				Is.EqualTo(new[] { "sort", "deviceId", "showName" }));
		});
	}

	[Test]
	public async Task TheEditor_TheDeviceChoice_OffersAutomatic_TheDetectedDevices_AndAnAbsentChosenOne()
	{
		var tree = await ConfigTree("""{"style":"singleRing","deviceId":"old-1"}""");

		var options = tree.Single(node => node.Id == "deviceId").Properties[UiConfigProperties.Options].EnumerateArray()
			.Select(option => option.GetProperty("value").GetString()).ToList();
		Assert.That(options, Is.EqualTo(new[] { "", "mouse-1", "kbd-1", "old-1" }));
	}

	[Test]
	public async Task TheEditor_TheOwnOptions_ShowOnlyForTheirStyles()
	{
		var tree = await ConfigTree("{}");

		string[] On(string id) => [.. tree.Single(node => node.Id == id).Properties[UiConfigProperties.VisibleWhen]
			.GetProperty("values").EnumerateArray().Select(value => value.GetString()!)];
		Assert.Multiple(() =>
		{
			Assert.That(On("sort"), Is.EqualTo(new[] { "barList" }));
			Assert.That(On("showName"), Is.EqualTo(new[] { "bigNumbers" }));
			Assert.That(On("deviceId"), Is.EqualTo(new[] { "singleRing" }));
		});
	}

	[Test]
	public async Task TheEditor_StillOffersTheDevicesTheMaxAndTheFlows()
	{
		var ids = (await ConfigTree("{}")).Select(node => node.Id).ToList();

		Assert.Multiple(() =>
		{
			Assert.That(ids, Has.Member(BatteryWidgetType.DevicesKey));
			Assert.That(ids, Has.Member(BatteryWidgetType.MaxDevicesKey));
			Assert.That(ids, Has.Member("flows"));
		});
	}

	// ---- descriptor -------------------------------------------------------------------------------------------

	[Test]
	public void TheDescriptor_Schema_DeclaresTheNewKeys()
	{
		using var schema = JsonDocument.Parse(BatteryWidgetType.Descriptor().DataSchema!);

		var properties = schema.RootElement.GetProperty("properties");
		Assert.Multiple(() =>
		{
			Assert.That(properties.GetProperty("style").GetProperty("type").GetString(), Is.EqualTo("string"));
			Assert.That(properties.GetProperty("sort").GetProperty("type").GetString(), Is.EqualTo("string"));
			Assert.That(properties.GetProperty("deviceId").GetProperty("type").GetString(), Is.EqualTo("string"));
			Assert.That(properties.GetProperty("showName").GetProperty("type").GetString(), Is.EqualTo("boolean"));
			Assert.That(properties.TryGetProperty("devices", out _), Is.True);
		});
	}

	[Test]
	public void TheDescriptor_DeclaresTheAppearancePropertiesTheWidgetHonors()
	{
		Assert.That(BatteryWidgetType.Descriptor().AppearanceProperties, Is.EquivalentTo(new[]
		{
			WidgetAppearanceProperty.BackgroundColor, WidgetAppearanceProperty.Label, WidgetAppearanceProperty.LabelColor,
			WidgetAppearanceProperty.Font, WidgetAppearanceProperty.AccentColor, WidgetAppearanceProperty.IconColor
		}));
	}

	// ---- the session ------------------------------------------------------------------------------------------

	[Test]
	public async Task TheSession_WithAnUnknownStyle_DrawsCurrent()
	{
		await using var session = await new BatteryUiProvider(new BatteryWidgetConfigTests.FakeSource(Snapshot(50))).CreateSessionAsync(
			BatteryWidgetConfigTests.WidgetRequest(Data("""{"style":"future"}""")), CancellationToken.None);

		Assert.That(BatteryWidgetConfigTests.Walk(session!.BuildTree().Root).Select(node => node.Id),
			Has.Some.EndsWith(".single").And.None.EndsWith(".batteryBackground"));
	}

	[Test]
	public async Task TheSession_WithAStyle_DrawsIt()
	{
		await using var session = await new BatteryUiProvider(new BatteryWidgetConfigTests.FakeSource(Snapshot(50, 60))).CreateSessionAsync(
			BatteryWidgetConfigTests.WidgetRequest(Data("""{"style":"barList","backgroundColor":"#112233"}""")), CancellationToken.None);

		Assert.That(BatteryWidgetConfigTests.Walk(session!.BuildTree().Root).Select(node => node.Id),
			Has.Some.EndsWith(".p0bar").And.Some.EndsWith(".batteryBackground"));
	}

	// ---- helpers ----------------------------------------------------------------------------------------------

	private static UiTestHost Render(BatterySnapshot snapshot, int columns, int rows, string? data)
	{
		var state = new UiState<BatteryWidgetState>(BatteryWidgetStateResolver.Resolve(snapshot));
		var host = UiTestHost.Render(
			data is null
				? BatteryWidgetView.Build(state)
				: BatteryWidgetView.Build(state, UiWidgetSafeArea.DefaultCornerRadius, BatteryWidgetLook.Parse(Data(data))),
			new UiSurface { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared });
		host.SetBox(columns, rows);
		return host;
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

	private static BatterySnapshot Snapshot(params int[] percents)
	{
		return BatteryProtocol.Parse(BatteryJson.Snapshot(
			[.. percents.Select((percent, index) => BatteryJson.Device("d" + index, "D" + index, percent))]))!;
	}

	// Seven devices: a pinned one, a low one, a charging one, one with no reading and the rest.
	private static BatterySnapshot Mixed()
	{
		return BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("a", "A", 90),
			BatteryJson.Device("b", "B", 8, level: "Low", lit: 1, pinned: true),
			BatteryJson.Device("c", "C", 40, level: "Charging", lit: 4, charge: "Charging"),
			BatteryJson.Device("d", "D", null, level: "Unknown", lit: 0),
			BatteryJson.Device("e", "E", 55),
			BatteryJson.Device("f", "F", 30),
			BatteryJson.Device("g", "G", 70)))!;
	}

	private static UiTestNode Node(UiTestHost host, string key)
	{
		return host.ByType(UiComponents.Text).Concat(host.ByType(UiComponents.Stack)).Concat(host.ByType(UiComponents.Icon))
			.Concat(host.ByType(UiComponents.Modifier)).Single(node => node.Id.EndsWith("." + key, StringComparison.Ordinal));
	}

	private static IEnumerable<UiTestNode> Flatten(UiTestNode node)
	{
		return new[] { node }.Concat(node.Children.SelectMany(Flatten));
	}

	private static UiTestNode Bar(UiTestHost host, int position)
	{
		return host.ByType(UiComponents.RangeBar).Single(node => node.Id.EndsWith($".p{position}bar", StringComparison.Ordinal));
	}

	private static UiTestNode Segment(UiTestHost host, int position, int segment)
	{
		return host.ByType(UiComponents.Shape).Single(node => node.Id.EndsWith($".p{position}seg{segment}", StringComparison.Ordinal));
	}

	private static UiTestNode PercentNode(UiTestHost host, int position)
	{
		return host.ByType(UiComponents.Text).Single(node => node.Id.EndsWith($".p{position}percent", StringComparison.Ordinal));
	}

	private static List<int> Rings(UiTestHost host)
	{
		return
		[
			.. host.ByType(UiComponents.Shape)
				.Select(node => node.Id[(node.Id.LastIndexOf('.') + 1)..])
				.Where(key => key.StartsWith('p') && key.EndsWith("seg0", StringComparison.Ordinal))
				.Select(key => int.Parse(key[1..^4], global::System.Globalization.CultureInfo.InvariantCulture))
		];
	}

	private static double RingPx(UiTestHost host)
	{
		return Px(Node(host, "p0ring").Property(UiComponentProperties.Frame)!.Value.GetProperty("width"));
	}

	// The percent each position shows, as the number inside the localized "{percent}%".
	private static List<string> Percents(UiTestHost host)
	{
		return
		[
			.. host.ByType(UiComponents.Text)
				.Where(node => node.Id.Contains("percent", StringComparison.Ordinal))
				.OrderBy(node => node.Id, StringComparer.Ordinal)
				.Select(node => Digits(node.Property("text")?.GetRawText() ?? string.Empty))
		];
	}

	private static string Digits(string raw)
	{
		var start = raw.IndexOf("\"percent\":\"", StringComparison.Ordinal);
		if (start < 0)
		{
			return raw;
		}

		start += "\"percent\":\"".Length;
		return raw[start..raw.IndexOf('"', start)];
	}

	private static List<string?> Names(UiTestHost host)
	{
		return
		[
			.. host.ByType(UiComponents.Text)
				.Where(node => node.Id.EndsWith("name", StringComparison.Ordinal))
				.OrderBy(node => node.Id, StringComparer.Ordinal)
				.Select(node => node.Text("text"))
		];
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

	private static string Dump(UiTestHost host)
	{
		static void Write(UiTestNode node, StringBuilder into)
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

		var text = new StringBuilder();
		Write(host.ByType(UiComponents.Modifier)[0], text);
		return text.ToString();
	}

	private static async Task<List<UiNode>> ConfigTree(string json)
	{
		var source = new BatteryWidgetConfigTests.FakeSource(new BatterySnapshot(true,
		[
			BatteryWidgetConfigTests.Device("mouse-1", 80, "Mouse"),
			BatteryWidgetConfigTests.Device("hidden-1", 10, "Hidden one", hidden: true),
			BatteryWidgetConfigTests.Device("kbd-1", 60, "Keyboard")
		]));
		await using var session = await new BatteryUiProvider(source).CreateSessionAsync(ConfigRequest(Data(json)), CancellationToken.None);
		return [.. BatteryWidgetConfigTests.Walk(session!.BuildTree().Root)];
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
					[UiConfigSurfaceAttributes.WidgetType] = JsonSerializer.SerializeToElement(BatteryWidgetType.QualifiedId),
					[UiConfigSurfaceAttributes.WidgetData] = data
				}
			}
		};
	}
}
