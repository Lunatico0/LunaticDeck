using MacroDeckHost.Integrations.LunaticBattery.Actions;
using System.Text.Json;
using MacroDeck.Sdk.Ui;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Config;
using MacroDeck.Ui.Model.Nodes;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Widgets;
using MacroDeckHost.Application.Widgets;
using MacroDeckHost.Infrastructure.Integrations;
using MacroDeckHost.Integrations.LunaticBattery;
using MacroDeckHost.Integrations.LunaticBattery.Models;
using MacroDeckHost.Integrations.LunaticBattery.Protocol;
using MacroDeckHost.Integrations.LunaticBattery.Widgets;
using MacroDeckHost.Tests.UnitTests.TestSupport;

namespace MacroDeckHost.Tests.UnitTests.LunaticBattery;

// The user picks which devices the widget shows and how many at most; a tap runs the user's flow, or opens
// the battery list when there is none. Empty means what it always did: every visible device.
[TestFixture]
internal sealed class BatteryWidgetConfigTests
{
	[Test]
	public void Descriptor_RunsFlows_HasConfiguration_AndOpensTheListByDefault()
	{
		var descriptor = BatteryWidgetType.Descriptor();

		Assert.Multiple(() =>
		{
			Assert.That(descriptor.SupportsFlows, Is.True);
			Assert.That(descriptor.HasConfiguration, Is.True);
			Assert.That(descriptor.DefaultShortPressAction, Is.Not.Null);
			Assert.That(descriptor.DefaultShortPressAction!.ActionId, Is.EqualTo(ShowDevicesActionDefinition.ActionId));
			Assert.That(descriptor.DataSchema, Is.Not.Null.And.Not.Empty);
		});
	}

	[Test]
	public void TheDefaultAction_IsOneTheIntegrationDeclares()
	{
		using var integration = new LunaticBatteryIntegration();

		var declared = integration.Actions.Select(action => action.Id).ToList();

		Assert.That(declared, Does.Contain(BatteryWidgetType.Descriptor().DefaultShortPressAction!.ActionId));
	}

	[Test]
	public void Descriptor_SchemaAcceptsTheDevicesTheMaxAndTheFlows()
	{
		using var schema = JsonDocument.Parse(BatteryWidgetType.Descriptor().DataSchema!);
		var properties = schema.RootElement.GetProperty("properties");
		var flows = properties.GetProperty("flows").GetProperty("type").EnumerateArray().Select(type => type.GetString());

		Assert.Multiple(() =>
		{
			Assert.That(flows, Is.EquivalentTo(new[] { "string", "array" }));
			Assert.That(properties.GetProperty(BatteryWidgetType.DevicesKey).GetProperty("type").GetString(), Is.EqualTo("array"));
			Assert.That(properties.GetProperty(BatteryWidgetType.MaxDevicesKey).GetProperty("type").GetString(), Is.EqualTo("integer"));
		});
	}

	[Test]
	public async Task Descriptor_SchemaValidatesWhatTheEditorWrites()
	{
		var registry = TestWidgetTypeProviders.Registry();
		using var integration = new LunaticBatteryIntegration();
		await new WidgetTypeProviderHost(registry, TimeProvider.System, Serilog.Core.Logger.None).StartAsync(integration);
		var schemas = new WidgetDataSchemaProvider(registry);
		var sample = JsonSerializer.SerializeToElement(new Dictionary<string, object?>
		{
			[BatteryWidgetType.DevicesKey] = new[] { "mouse-1", "kbd-1" },
			[BatteryWidgetType.MaxDevicesKey] = 3,
			["flows"] = new object[] { new { triggerType = "onShortPress", children = Array.Empty<object>() } }
		});

		Assert.Multiple(() =>
		{
			Assert.That(schemas.TryGet(BatteryWidgetType.QualifiedId, out var schema), Is.True);
			Assert.That(WidgetDataSchema.Validate(schema!, sample), Is.Empty);
		});
	}

	[Test]
	public void TheFilter_ReadsTheDevicesAndTheMax()
	{
		var data = JsonSerializer.SerializeToElement(new Dictionary<string, object?>
		{
			[BatteryWidgetType.DevicesKey] = new[] { "b", "a" },
			[BatteryWidgetType.MaxDevicesKey] = 2
		});

		var filter = BatteryWidgetFilter.Parse(data);

		Assert.Multiple(() =>
		{
			Assert.That(filter.DeviceIds, Is.EqualTo(new[] { "b", "a" }));
			Assert.That(filter.Max, Is.EqualTo(2));
		});
	}

	[TestCase("{}")]
	[TestCase("""{"devices":"nope","maxDevices":"x"}""")]
	[TestCase("""{"devices":[1,null,""],"maxDevices":0}""")]
	[TestCase("""{"devices":[],"maxDevices":-4}""")]
	[TestCase("[]")]
	public void TheFilter_ReadsNothingFromEmptyOrBadData(string json)
	{
		using var document = JsonDocument.Parse(json);

		var filter = BatteryWidgetFilter.Parse(document.RootElement);

		Assert.Multiple(() =>
		{
			Assert.That(filter.DeviceIds, Is.Empty);
			Assert.That(filter.Max, Is.Null);
		});
	}

	[Test]
	public void NoFilter_KeepsEveryVisibleDevice_PinnedFirst()
	{
		var state = BatteryWidgetStateResolver.Resolve(Snapshot(("a", 50, false), ("b", 40, true), ("c", 30, false)), BatteryWidgetFilter.None);

		Assert.That(state.Devices.Select(device => device.Id), Is.EqualTo(new[] { "b", "a", "c" }));
	}

	[Test]
	public void ChosenDevices_AreTheOnlyOnesShown_InTheDisplayOrder()
	{
		var filter = new BatteryWidgetFilter(["c", "a"], null);

		var state = BatteryWidgetStateResolver.Resolve(Snapshot(("a", 50, false), ("b", 40, true), ("c", 30, false)), filter);

		Assert.Multiple(() =>
		{
			Assert.That(state.Devices.Select(device => device.Id), Is.EqualTo(new[] { "a", "c" }));
			Assert.That(state.Primary!.Id, Is.EqualTo("c"), "the 1x1 draws the lowest of the chosen ones");
		});
	}

	[Test]
	public void AChosenDeviceThatIsNotThere_IsOmitted_AndNothingBreaks()
	{
		var filter = new BatteryWidgetFilter(["gone", "b"], null);

		var state = BatteryWidgetStateResolver.Resolve(Snapshot(("a", 50, false), ("b", 40, false)), filter);

		Assert.Multiple(() =>
		{
			Assert.That(state.IsOpen, Is.True);
			Assert.That(state.Devices.Select(device => device.Id), Is.EqualTo(new[] { "b" }));
		});
	}

	[Test]
	public void WhenEveryChosenDeviceIsGone_NothingIsShown_AndItIsStillOpen()
	{
		var filter = new BatteryWidgetFilter(["gone"], null);

		var state = BatteryWidgetStateResolver.Resolve(Snapshot(("a", 50, false)), filter);

		Assert.Multiple(() =>
		{
			Assert.That(state.IsOpen, Is.True);
			Assert.That(state.Devices, Is.Empty);
			Assert.That(state.Primary, Is.Null);
		});
	}

	[Test]
	public void AChosenDeviceTheUserHidInLunaticBattery_StaysHidden()
	{
		var snapshot = new BatterySnapshot(true, [Device("a", 50, hidden: true), Device("b", 40)]);

		var state = BatteryWidgetStateResolver.Resolve(snapshot, new BatteryWidgetFilter(["a", "b"], null));

		Assert.That(state.Devices.Select(device => device.Id), Is.EqualTo(new[] { "b" }));
	}

	[Test]
	public void TheMax_CapsTheDevices_InTheDisplayOrder()
	{
		var state = BatteryWidgetStateResolver.Resolve(
			Snapshot(("a", 50, false), ("b", 40, true), ("c", 30, false), ("d", 20, false)),
			new BatteryWidgetFilter([], 2));

		Assert.That(state.Devices.Select(device => device.Id), Is.EqualTo(new[] { "b", "a" }));
	}

	[Test]
	public void TheMax_AppliesAfterTheChoice()
	{
		var state = BatteryWidgetStateResolver.Resolve(
			Snapshot(("a", 50, false), ("b", 40, false), ("c", 30, false), ("d", 20, false)),
			new BatteryWidgetFilter(["b", "c", "d", "gone"], 2));

		Assert.That(state.Devices.Select(device => device.Id), Is.EqualTo(new[] { "b", "c" }));
	}

	[Test]
	public void WhenLunaticBatteryIsNotOpen_TheFilterChangesNothing()
	{
		var state = BatteryWidgetStateResolver.Resolve(BatterySnapshot.NotOpen, new BatteryWidgetFilter(["a"], 1));

		Assert.Multiple(() =>
		{
			Assert.That(state.IsOpen, Is.False);
			Assert.That(state.Devices, Is.Empty);
		});
	}

	[Test]
	public async Task TheWidget_DrawsOnlyTheChosenDevices_AndFollowsTheSnapshot()
	{
		var source = new FakeSource(new BatterySnapshot(true,
		[
			Device("m", 50, "Mouse"), Device("k", 40, "Keyboard"), Device("h", 30, "Headset")
		]));
		var data = JsonSerializer.SerializeToElement(new Dictionary<string, object?>
		{
			[BatteryWidgetType.DevicesKey] = new[] { "m", "h" }
		});

		await using var session = await new BatteryUiProvider(source).CreateSessionAsync(WidgetRequest(data), CancellationToken.None);

		var first = Everything(session!);
		source.Publish(new BatterySnapshot(true, [Device("m", 50, "Mouse"), Device("k", 40, "Keyboard")]));
		var second = Everything(session!);
		Assert.Multiple(() =>
		{
			Assert.That(first, Does.Contain("Mouse").And.Contain("Headset").And.Not.Contain("Keyboard"));
			Assert.That(second, Does.Contain("Mouse").And.Not.Contain("Headset").And.Not.Contain("Keyboard"),
				"the device that left is omitted and the unchosen one stays out");
		});
	}

	[Test]
	public async Task TheWidget_WithNoChoice_DrawsEveryVisibleDevice()
	{
		var source = new FakeSource(new BatterySnapshot(true, [Device("m", 50, "Mouse"), Device("k", 40, "Keyboard")]));

		await using var session = await new BatteryUiProvider(source)
			.CreateSessionAsync(WidgetRequest(JsonSerializer.SerializeToElement(new { })), CancellationToken.None);

		Assert.That(Everything(session!), Does.Contain("Mouse").And.Contain("Keyboard"));
	}

	[Test]
	public async Task TheConfigSurface_OffersTheDetectedDevices_AndTheMax_AndTheFlows()
	{
		var source = new FakeSource(new BatterySnapshot(true,
		[
			Device("mouse-1", 80, "Mouse"),
			Device("hidden-1", 10, "Hidden one", hidden: true),
			Device("kbd-1", 60, "Keyboard")
		]));
		var data = JsonSerializer.SerializeToElement(new Dictionary<string, object?>
		{
			[BatteryWidgetType.DevicesKey] = new[] { "kbd-1", "old-1" },
			[BatteryWidgetType.MaxDevicesKey] = 3,
			["flows"] = new object[] { new { triggerType = "onLongPress", children = Array.Empty<object>() } }
		});

		await using var session = await new BatteryUiProvider(source).CreateSessionAsync(ConfigRequest(data), CancellationToken.None);

		var nodes = Walk(session!.BuildTree().Root).ToList();
		var devices = nodes.Single(node => node.Type == UiConfigPrimitives.MultiSelect);
		var max = nodes.Single(node => node.Id.EndsWith(BatteryWidgetType.MaxDevicesKey, StringComparison.Ordinal));
		var flows = nodes.Single(node => node.Type == UiConfigPrimitives.ActionsListEditor);
		var options = devices.Properties[UiConfigProperties.Options].GetRawText();
		Assert.Multiple(() =>
		{
			Assert.That(options, Does.Contain("mouse-1").And.Contain("Mouse").And.Contain("kbd-1").And.Contain("Keyboard"));
			Assert.That(options, Does.Not.Contain("hidden-1"), "a device hidden in Lunatic Battery is not offered");
			Assert.That(options, Does.Contain("old-1"), "a chosen device that is gone is still listed so it can be unchosen");
			Assert.That(devices.Properties[UiComponentProperties.Value].GetRawText(), Is.EqualTo("[\"kbd-1\",\"old-1\"]"));
			Assert.That(max.Properties[UiComponentProperties.Value].GetRawText(), Is.EqualTo("3"));
			Assert.That(flows.Properties[UiComponentProperties.Value].GetRawText(), Does.Contain("onLongPress"));
		});
	}

	[Test]
	public async Task TheConfigSurface_WhenLunaticBatteryIsNotOpen_StillShowsTheChoiceAndTheMax()
	{
		var data = JsonSerializer.SerializeToElement(new Dictionary<string, object?>
		{
			[BatteryWidgetType.DevicesKey] = new[] { "kbd-1" }
		});

		await using var session = await new BatteryUiProvider(new FakeSource(BatterySnapshot.NotOpen))
			.CreateSessionAsync(ConfigRequest(data), CancellationToken.None);

		var nodes = Walk(session!.BuildTree().Root).ToList();
		var devices = nodes.Single(node => node.Type == UiConfigPrimitives.MultiSelect);
		Assert.Multiple(() =>
		{
			Assert.That(devices.Properties[UiConfigProperties.Options].GetRawText(), Does.Contain("kbd-1"));
			Assert.That(nodes.Any(node => node.Id.EndsWith(BatteryWidgetType.MaxDevicesKey, StringComparison.Ordinal)), Is.True);
		});
	}

	[Test]
	public async Task TheConfigSurface_ForAnotherWidgetType_IsNotOurs()
	{
		var session = await new BatteryUiProvider(new FakeSource(BatterySnapshot.NotOpen)).CreateSessionAsync(
			ConfigRequest(JsonSerializer.SerializeToElement(new { }), "app.macro-deck.ping::ping-status"), CancellationToken.None);

		Assert.That(session, Is.Null);
	}

	[Test]
	public void Protocol_ReadsWhenTheDeviceWasLastRead()
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(BatteryJson.Device("a", "A", 50)))!;

		Assert.That(snapshot.Devices[0].LastReadAt, Is.EqualTo(new DateTimeOffset(2026, 11, 28, 15, 40, 12, TimeSpan.Zero)));
	}

	[Test]
	public void Protocol_ALastReadThatIsNullOrNotATime_ReadsAsNone()
	{
		var withNull = BatteryProtocol.Parse(
			"""{"type":"snapshot","version":1,"devices":[{"id":"a","displayName":"A","lastReadAt":null}]}""")!;
		var withJunk = BatteryProtocol.Parse(
			"""{"type":"snapshot","version":1,"devices":[{"id":"a","displayName":"A","lastReadAt":"yesterday"}]}""")!;

		Assert.Multiple(() =>
		{
			Assert.That(withNull.Devices[0].LastReadAt, Is.Null);
			Assert.That(withJunk.Devices[0].LastReadAt, Is.Null);
		});
	}

	internal static LunaticBatteryDevice Device(
		string id,
		int percent,
		string? name = null,
		bool pinned = false,
		bool hidden = false,
		DeviceLevel level = DeviceLevel.High,
		DeviceCharge charge = DeviceCharge.Discharging,
		DateTimeOffset? lastReadAt = null)
	{
		return new LunaticBatteryDevice(id, name ?? id.ToUpperInvariant(), DeviceKind.Mouse, percent, charge, level, 4, 20,
			pinned, hidden, lastReadAt);
	}

	private static BatterySnapshot Snapshot(params (string Id, int Percent, bool Pinned)[] devices)
	{
		return new BatterySnapshot(true, [.. devices.Select(device => Device(device.Id, device.Percent, pinned: device.Pinned))]);
	}

	// Every property of every node as text: enough to tell which device names reached the tree.
	private static string Everything(MacroDeck.Sdk.Ui.IUiSession session)
	{
		return string.Join("\n", Walk(session.BuildTree().Root)
			.SelectMany(node => node.Properties.Values.Select(value => value.GetRawText())));
	}

	internal static UiSessionRequest WidgetRequest(JsonElement data)
	{
		return new UiSessionRequest
		{
			UiModelVersion = 1,
			Surface = new UiSurface
			{
				Kind = UiSurfaceKinds.Widget,
				SessionMode = UiSessionModes.Shared,
				Attributes = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
				{
					[UiWidgetSurfaceAttributes.WidgetType] = JsonSerializer.SerializeToElement(BatteryWidgetType.QualifiedId),
					[UiWidgetSurfaceAttributes.Data] = data
				}
			}
		};
	}

	private static UiSessionRequest ConfigRequest(JsonElement data, string? widgetType = null)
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
					[UiConfigSurfaceAttributes.WidgetType] = JsonSerializer.SerializeToElement(widgetType ?? BatteryWidgetType.QualifiedId),
					[UiConfigSurfaceAttributes.WidgetData] = data
				}
			}
		};
	}

	internal static IEnumerable<UiNode> Walk(UiNode node)
	{
		return new[] { node }.Concat(node.Children.SelectMany(Walk)).Concat(node.Fallback is null ? [] : Walk(node.Fallback));
	}

	internal sealed class FakeSource(BatterySnapshot current) : IBatteryWidgetSource
	{
		private EventHandler? _changed;

		public int Subscribers { get; private set; }

		public BatterySnapshot Current { get; private set; } = current;

		public event EventHandler? Changed
		{
			add
			{
				_changed += value;
				Subscribers++;
			}
			remove
			{
				_changed -= value;
				Subscribers--;
			}
		}

		public void Publish(BatterySnapshot snapshot)
		{
			Current = snapshot;
			_changed?.Invoke(this, EventArgs.Empty);
		}
	}
}
