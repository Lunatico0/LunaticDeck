using System.Globalization;
using System.Text;
using MacroDeck.Plugin.Protocol.Limits;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Testing;
using MacroDeckHost.Integrations.LunaticBattery.Models;
using MacroDeckHost.Integrations.LunaticBattery.Protocol;
using MacroDeckHost.Integrations.LunaticBattery.Widgets;
using MacroDeckHost.Integrations.LunaticShared;

namespace MacroDeckHost.Tests.UnitTests.LunaticBattery;

[TestFixture]
internal sealed class BatteryWidgetViewTests
{
	private const string Widget = "Integrations.LunaticBattery.Widget.";

	[Test]
	public void Small_ManyDevices_DrawsOneRing_WithItsPercent_AndNoPlusN()
	{
		var host = Render(Snapshot(90, 10, 50, 30, 70), 1, 1);

		Assert.Multiple(() =>
		{
			Assert.That(Rings(host), Is.EqualTo(new[] { 0 }));
			Assert.That(Percents(host), Is.EqualTo(new[] { "10" }));
			Assert.That(Texts(host), Has.None.Contains(Widget + "More"));
		});
	}

	[Test]
	public void Small_ThePercentIsCentered()
	{
		var host = Render(Snapshot(42), 1, 1);

		Assert.That(PercentNode(host, 0).Text("align"), Is.EqualTo(UiComponentAlignments.Center));
	}

	[Test]
	public void Small_LowDeviceIsDrawnInDanger_ChargingGetsItsBolt()
	{
		var low = BatteryProtocol.Parse(BatteryJson.Snapshot(BatteryJson.Device("a", "A", 8, level: "Low", lit: 1)))!;
		var charging = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("a", "A", 40, level: "Charging", lit: 4, charge: "Charging")))!;

		var lowHost = Render(low, 1, 1);
		var chargingHost = Render(charging, 1, 1);

		Assert.Multiple(() =>
		{
			Assert.That(PercentNode(lowHost, 0).Text("color"), Is.EqualTo(LunaticPalette.Danger));
			Assert.That(Segment(lowHost, 0, 0).Text("color"), Is.EqualTo(LunaticPalette.Danger));
			Assert.That(chargingHost.ByType(UiComponents.Icon).Count(node => node.Id.EndsWith(".p0bolt", StringComparison.Ordinal)), Is.EqualTo(1));
		});
	}

	[Test]
	public void Primary_PinnedWinsEvenIfAnotherIsLower()
	{
		var devices = Resolved(
			BatteryJson.Device("a", "A", 5),
			BatteryJson.Device("p", "P", 90, pinned: true),
			BatteryJson.Device("b", "B", 20));

		Assert.That(BatteryWidgetLayout.Primary(devices)?.Id, Is.EqualTo("p"));
	}

	[Test]
	public void Primary_WithoutPinned_TheLowestWins()
	{
		var devices = Resolved(
			BatteryJson.Device("a", "A", 60),
			BatteryJson.Device("b", "B", 12),
			BatteryJson.Device("c", "C", 30));

		Assert.That(BatteryWidgetLayout.Primary(devices)?.Id, Is.EqualTo("b"));
	}

	[Test]
	public void Primary_ChargingOrUnknownDoNotBeatAKnownReading()
	{
		var devices = Resolved(
			BatteryJson.Device("u", "U", null, level: "Unknown", lit: 0),
			BatteryJson.Device("c", "C", 10, level: "Charging", lit: 1, charge: "Charging"),
			BatteryJson.Device("k", "K", 80));

		Assert.That(BatteryWidgetLayout.Primary(devices)?.Id, Is.EqualTo("k"));
	}

	[Test]
	public void Primary_NoDevices_IsNull()
	{
		Assert.That(BatteryWidgetLayout.Primary([]), Is.Null);
	}

	[Test]
	public void Small_NoDevices_SaysSo()
	{
		var host = Render(Snapshot(), 1, 1);

		Assert.Multiple(() =>
		{
			Assert.That(Rings(host), Is.Empty);
			Assert.That(Texts(host), Has.Some.Contains(Widget + "NoDevices"));
		});
	}

	[Test]
	public void NotOpen_SaysLunaticBatteryIsNotOpen_Dimmed()
	{
		var host = Render(BatterySnapshot.NotOpen, 2, 1);

		Assert.Multiple(() =>
		{
			Assert.That(Rings(host), Is.Empty);
			Assert.That(Texts(host), Has.Some.Contains("Integrations.LunaticBattery.Errors.NotOpen"));
			Assert.That(host.ById(BatteryWidgetView.Root).Number("opacity"), Is.EqualTo(LunaticPalette.OfflineOpacity));
		});
	}

	[Test]
	public void Open_IsNotDimmed()
	{
		var host = Render(Snapshot(50), 1, 1);

		Assert.That(host.ById(BatteryWidgetView.Root).Number("opacity"), Is.EqualTo(1));
	}

	[Test]
	public void Wide_IsARowOfRings_WithThePercentBelowEach()
	{
		var host = Render(Snapshot(82, 35, 60), 2, 1);

		var row = host.ByType(UiComponents.Stack).Single(node => node.Id.EndsWith(".row4", StringComparison.Ordinal));
		var first = host.ByType(UiComponents.Stack).Single(node => node.Id.EndsWith(".p0", StringComparison.Ordinal));
		Assert.Multiple(() =>
		{
			Assert.That(row.Text("direction"), Is.EqualTo(UiComponentDirections.Horizontal));
			Assert.That(first.Text("direction"), Is.EqualTo(UiComponentDirections.Vertical));
			Assert.That(Rings(host), Is.EqualTo(new[] { 0, 1, 2 }));
			Assert.That(Percents(host), Is.EqualTo(new[] { "82", "35", "60" }));
		});
	}

	[Test]
	public void Tall_IsAColumnOfRings()
	{
		var host = Render(Snapshot(82, 35, 60), 1, 2);

		var column = host.ByType(UiComponents.Stack)
			.Single(node => node.Id.EndsWith(".column4", StringComparison.Ordinal));
		Assert.Multiple(() =>
		{
			Assert.That(column.Text("direction"), Is.EqualTo(UiComponentDirections.Vertical));
			Assert.That(Rings(host), Is.EqualTo(new[] { 0, 1, 2 }));
			Assert.That(Percents(host), Is.EqualTo(new[] { "82", "35", "60" }));
		});
	}

	[TestCase(2, 1, "row4")]
	[TestCase(1, 2, "column4")]
	public void Line_WithSeveralDevices_SpreadsThemEvenly(int width, int height, string line)
	{
		var host = Render(Snapshot(30, 21), width, height);

		// Space-between with an empty stack at each end: the edges get the same space as between devices.
		var stack = host.ByType(UiComponents.Stack).Single(node => node.Id.EndsWith("." + line, StringComparison.Ordinal));
		Assert.Multiple(() =>
		{
			Assert.That(stack.Text("justify"), Is.EqualTo(UiComponentJustify.SpaceBetween));
			Assert.That(stack.Children[0].Id, Does.EndWith(".edgeStart"));
			Assert.That(stack.Children[^1].Id, Does.EndWith(".edgeEnd"));
			Assert.That(stack.Children[0].Children, Is.Empty);
			Assert.That(stack.Children[^1].Children, Is.Empty);
		});
	}

	[TestCase(2, 1, "row4")]
	[TestCase(1, 2, "column4")]
	public void Line_WithOneDevice_KeepsItCentered(int width, int height, string line)
	{
		var host = Render(Snapshot(30), width, height);

		var stack = host.ByType(UiComponents.Stack).Single(node => node.Id.EndsWith("." + line, StringComparison.Ordinal));
		Assert.That(stack.Text("justify"), Is.EqualTo(UiComponentJustify.Center));
	}

	[Test]
	public void Wide_WithMoreThanFit_ShowsPlusN()
	{
		var host = Render(Snapshot(90, 80, 70, 60, 50), 2, 1);

		Assert.Multiple(() =>
		{
			Assert.That(Rings(host), Has.Count.EqualTo(3));
			Assert.That(Texts(host), Has.Some.Contains(Widget + "More").And.Contains("2"));
		});
	}

	[Test]
	public void Hidden_AreNotShown_AndPinnedGoFirst()
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("a", "A", 11),
			BatteryJson.Device("b", "B", 22, hidden: true),
			BatteryJson.Device("c", "C", 33, pinned: true)))!;

		var host = Render(snapshot, 2, 1);

		Assert.That(Percents(host), Is.EqualTo(new[] { "33", "11" }));
	}

	[Test]
	public void Ring_LightsLitSegmentsInTheLevelColor_TheRestInTheEdgeColor()
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("a", "A", 35, level: "Medium", lit: 3)))!;

		var host = Render(snapshot, 2, 1);

		var colors = Enumerable.Range(0, 8).Select(segment => Segment(host, 0, segment).Text("color")).ToList();
		Assert.That(colors, Is.EqualTo(new[]
		{
			LunaticPalette.Warning, LunaticPalette.Warning, LunaticPalette.Warning,
			LunaticPalette.ControlEdge, LunaticPalette.ControlEdge, LunaticPalette.ControlEdge,
			LunaticPalette.ControlEdge, LunaticPalette.ControlEdge
		}));
	}

	[TestCase(DeviceLevel.High, LunaticPalette.Success)]
	[TestCase(DeviceLevel.Medium, LunaticPalette.Warning)]
	[TestCase(DeviceLevel.Low, LunaticPalette.Danger)]
	[TestCase(DeviceLevel.Charging, LunaticPalette.Info)]
	[TestCase(DeviceLevel.Unknown, LunaticPalette.InkMuted)]
	public void LevelColor_FollowsTheSpec(DeviceLevel level, string color)
	{
		Assert.That(BatteryWidgetView.LevelColor(level), Is.EqualTo(color));
	}

	[Test]
	public void LowPercent_IsDrawnInDanger_OthersInInk()
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("a", "A", 8, level: "Low", lit: 1),
			BatteryJson.Device("b", "B", 80, level: "High", lit: 7)))!;

		var host = Render(snapshot, 2, 1);

		Assert.Multiple(() =>
		{
			Assert.That(PercentNode(host, 0).Text("color"), Is.EqualTo(LunaticPalette.Danger));
			Assert.That(PercentNode(host, 1).Text("color"), Is.EqualTo(LunaticPalette.Ink));
		});
	}

	[TestCase(2, 1)]
	[TestCase(1, 1)]
	public void LowDevice_DrawsItsKindIconInDanger_OthersInInk(int width, int height)
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("a", "A", 8, level: "Low", lit: 1),
			BatteryJson.Device("b", "B", 80, level: "High", lit: 7)))!;

		var host = Render(snapshot, width, height);

		var kinds = host.ByType(UiComponents.Icon)
			.Where(node => node.Id.EndsWith("kind", StringComparison.Ordinal))
			.ToDictionary(node => node.Id[(node.Id.LastIndexOf('.') + 1)..], node => node.Text("color"));
		Assert.Multiple(() =>
		{
			Assert.That(kinds["p0kind"], Is.EqualTo(LunaticPalette.Danger));
			if (kinds.TryGetValue("p1kind", out var other))
			{
				Assert.That(other, Is.EqualTo(LunaticPalette.Ink));
			}
		});
	}

	[Test]
	public void Charging_AddsABoltInInfo_OthersHaveNone()
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("a", "A", 40, level: "Charging", lit: 4, charge: "Charging"),
			BatteryJson.Device("b", "B", 80)))!;

		var host = Render(snapshot, 2, 1);

		var bolts = host.ByType(UiComponents.Icon).Where(node => node.Id.EndsWith("bolt", StringComparison.Ordinal)).ToList();
		Assert.That(bolts, Has.Count.EqualTo(1));
		Assert.Multiple(() =>
		{
			Assert.That(bolts[0].Id, Does.EndWith(".p0bolt"));
			Assert.That(bolts[0].Text("icon"), Is.EqualTo(UiIcons.Zap));
			Assert.That(bolts[0].Text("color"), Is.EqualTo(LunaticPalette.Info));
		});
	}

	[Test]
	public void UnknownPercent_ShowsNoPercentText()
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("a", "A", null, level: "Unknown", lit: 0)))!;

		var host = Render(snapshot, 2, 1);

		Assert.That(PercentNode(host, 0).Property("text")?.GetRawText(), Does.Contain(Widget + "NoPercent"));
	}

	[TestCase("Mouse", UiIcons.DeviceMouse)]
	[TestCase("Keyboard", UiIcons.DeviceKeyboard)]
	[TestCase("Headset", UiIcons.DeviceHeadphones)]
	[TestCase("Gamepad", UiIcons.DeviceGamepad)]
	[TestCase("Other", UiIcons.Battery)]
	public void TheKindIconSitsInTheCenter(string kind, string icon)
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(BatteryJson.Device("a", "A", 50, kind)))!;

		var host = Render(snapshot, 1, 1);

		var glyph = host.ByType(UiComponents.Icon).Single(node => node.Id.EndsWith(".p0kind", StringComparison.Ordinal));
		Assert.That(glyph.Text("icon"), Is.EqualTo(icon));
	}

	[Test]
	public void Segments_StartAtTwelve_AndGoClockwise()
	{
		var starts = Enumerable.Range(0, 8).Select(index => Start(BatteryWidgetView.SegmentPath(index))).ToList();

		Assert.Multiple(() =>
		{
			Assert.That(starts[0].X, Is.GreaterThan(0.5).And.LessThan(0.6), "just right of 12");
			Assert.That(starts[0].Y, Is.LessThan(0.05), "at the top");
			Assert.That(starts[2].X, Is.GreaterThan(0.95), "3 o'clock is the third segment");
			Assert.That(starts[4].Y, Is.GreaterThan(0.95), "6 o'clock is the fifth segment");
			Assert.That(starts[6].X, Is.LessThan(0.05), "9 o'clock is the seventh segment");
			Assert.That(BatteryWidgetView.SegmentPath(0), Does.StartWith("M").And.EndWith("Z"));
		});
	}

	[Test]
	public void Fit_AllFit_KeepsDisplayOrder()
	{
		var devices = Visible(90, 10, 50);

		var fit = BatteryWidgetLayout.Fit(devices, 4);

		Assert.That(fit.Shown.Select(device => device.Percent), Is.EqualTo(new int?[] { 90, 10, 50 }));
		Assert.That(fit.More, Is.Zero);
	}

	[Test]
	public void Fit_TooMany_KeepsPinnedThenLowest_InDisplayOrder()
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("p", "P", 95, pinned: true),
			BatteryJson.Device("a", "A", 90),
			BatteryJson.Device("b", "B", 10),
			BatteryJson.Device("u", "U", null, level: "Unknown", lit: 0),
			BatteryJson.Device("c", "C", 50),
			BatteryJson.Device("d", "D", 30)))!;
		var devices = BatteryWidgetStateResolver.Resolve(snapshot).Devices;

		var fit = BatteryWidgetLayout.Fit(devices, 4);

		Assert.That(fit.Shown.Select(device => device.Id), Is.EqualTo(new[] { "p", "b", "d" }));
		Assert.That(fit.More, Is.EqualTo(3));
	}

	[Test]
	public void Fit_UnknownPercentGoesLast_AndTiesKeepDisplayOrder()
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("u", "U", null, level: "Unknown", lit: 0),
			BatteryJson.Device("a", "A", 40),
			BatteryJson.Device("b", "B", 40),
			BatteryJson.Device("c", "C", 40),
			BatteryJson.Device("d", "D", 80)))!;
		var devices = BatteryWidgetStateResolver.Resolve(snapshot).Devices;

		var fit = BatteryWidgetLayout.Fit(devices, 4);

		Assert.That(fit.Shown.Select(device => device.Id), Is.EqualTo(new[] { "a", "b", "c" }));
	}

	[Test]
	public void State_RedrawsWhenTheSnapshotChanges()
	{
		var state = new UiState<BatteryWidgetState>(BatteryWidgetStateResolver.Resolve(Snapshot(50)));
		var host = UiTestHost.Render(BatteryWidgetView.Build(state),
			new UiSurface { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared });
		host.SetBox(2, 1);

		state.Set(BatteryWidgetStateResolver.Resolve(Snapshot(50, 20)));

		Assert.That(Percents(host), Is.EqualTo(new[] { "50", "20" }));
	}

	[TestCase(1, 1)]
	[TestCase(2, 1)]
	[TestCase(4, 1)]
	[TestCase(1, 2)]
	[TestCase(1, 4)]
	[TestCase(2, 2)]
	public void TheTree_StaysUnderTheProtocolLimits_WithSixtyFourDevices(int columns, int rows)
	{
		var host = Render(Snapshot([.. Enumerable.Range(0, 64)]), columns, rows);

		var json = host.ToCanonicalJson();
		var nodes = json.Split("\"type\":").Length - 1;
		Assert.Multiple(() =>
		{
			Assert.That(Encoding.UTF8.GetByteCount(json), Is.LessThan(ProtocolLimits.MaxUiTreeBytes));
			Assert.That(nodes, Is.LessThan(ProtocolLimits.MaxUiNodesPerTree));
		});
	}

	private static UiTestHost Render(BatterySnapshot snapshot, int columns, int rows)
	{
		var state = new UiState<BatteryWidgetState>(BatteryWidgetStateResolver.Resolve(snapshot));
		var host = UiTestHost.Render(BatteryWidgetView.Build(state),
			new UiSurface { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared });
		host.SetBox(columns, rows);
		return host;
	}

	private static BatterySnapshot Snapshot(params int[] percents)
	{
		return BatteryProtocol.Parse(BatteryJson.Snapshot(
			[.. percents.Select((percent, index) => BatteryJson.Device("d" + index, "D" + index, percent))]))!;
	}

	private static IReadOnlyList<LunaticBatteryDevice> Resolved(params string[] devices)
	{
		return BatteryWidgetStateResolver.Resolve(BatteryProtocol.Parse(BatteryJson.Snapshot(devices))!).Devices;
	}

	private static IReadOnlyList<LunaticBatteryDevice> Visible(params int[] percents)
	{
		return BatteryWidgetStateResolver.Resolve(Snapshot(percents)).Devices;
	}

	// The positions that draw a ring, read from their first segment.
	private static List<int> Rings(UiTestHost host)
	{
		return
		[
			.. host.ByType(UiComponents.Shape)
				.Select(node => node.Id[(node.Id.LastIndexOf('.') + 1)..])
				.Where(key => key.StartsWith('p') && key.EndsWith("seg0", StringComparison.Ordinal))
				.Select(key => int.Parse(key[1..^4], CultureInfo.InvariantCulture))
		];
	}

	private static UiTestNode Segment(UiTestHost host, int position, int segment)
	{
		return host.ByType(UiComponents.Shape)
			.Single(node => node.Id.EndsWith($".p{position}seg{segment}", StringComparison.Ordinal));
	}

	private static UiTestNode PercentNode(UiTestHost host, int position)
	{
		return host.ByType(UiComponents.Text)
			.Single(node => node.Id.EndsWith($".p{position}percent", StringComparison.Ordinal));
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
			return string.Empty;
		}

		start += "\"percent\":\"".Length;
		return raw[start..raw.IndexOf('"', start)];
	}

	private static (double X, double Y) Start(string path)
	{
		var parts = path[1..].Trim().Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
		return (double.Parse(parts[0], CultureInfo.InvariantCulture), double.Parse(parts[1], CultureInfo.InvariantCulture));
	}

	private static List<string> Texts(UiTestHost host)
	{
		return [.. host.ByType(UiComponents.Text).Select(node => node.Property("text")?.GetRawText() ?? string.Empty)];
	}
}
