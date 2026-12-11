using System.Globalization;
using System.Text.Json;
using MacroDeck.Ui.Config;
using MacroDeck.Ui.Config.Options;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Runtime;
using MacroDeckHost.Integrations.LunaticBattery.Models;
using Strings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticBattery.Widget;

namespace MacroDeckHost.Integrations.LunaticBattery.Widgets;

// The editor's view of the Battery widget: which devices to show and how many, the border, and the actions
// list every deck button has.
internal static class BatteryWidgetConfigView
{
	private static readonly JsonElement _emptyArray = JsonDocument.Parse("[]").RootElement.Clone();

	private static readonly int[] _presets = [1, 2, 3, 4, 6, 8, 12];

	public static UiElement Build(JsonElement data, BatterySnapshot snapshot)
	{
		var filter = BatteryWidgetFilter.Parse(data);
		var devices = new UiState<IReadOnlyList<string>>(filter.DeviceIds);
		var max = new UiState<double>(filter.Max ?? 0);
		var flows = new UiState<JsonElement>(ReadFlows(data));

		return new UiWidgetConfiguration
		{
			Key = "root",
			Properties = new UiWidgetProperties
			{
				Key = "properties",
				Children =
				[
					new UiHeading { Key = "heading", Text = Strings.Name() },
					new UiMultiSelectInput
					{
						Key = BatteryWidgetType.DevicesKey,
						Label = Strings.Config.Devices(),
						Description = Strings.Config.DevicesDescription(),
						Binding = Bind.To(devices),
						Options = UiValue.Of<IReadOnlyList<UiOption>>(Options(snapshot, filter))
					},
					new UiNumberInput
					{
						Key = BatteryWidgetType.MaxDevicesKey,
						Label = Strings.Config.MaxDevices(),
						Description = Strings.Config.MaxDevicesDescription(),
						Binding = Bind.To(max),
						Min = 0,
						Max = BatteryWidgetFilter.MaxLimit,
						Step = 1,
						Options = UiValue.Of<IReadOnlyList<UiOption>>(
						[
							UiOption.Of("0", Strings.Config.AllDevices()),
							.. _presets.Select(preset => UiOption.Of(preset.ToString(CultureInfo.InvariantCulture)))
						])
					},
					UiWidgetAppearance.Section(data, UiWidgetAppearanceFields.Border)
				]
			},
			Editor = new UiWidgetEditor
			{
				Key = "editor",
				Children = [new UiActionsListEditor { Key = "flows", Binding = Bind.To(flows), CanRun = true }]
			}
		};
	}

	// The devices detected now (not the ones hidden in Lunatic Battery), then any chosen id that is not there
	// at the moment, so the user can still see it and unchoose it.
	private static List<UiOption> Options(BatterySnapshot snapshot, BatteryWidgetFilter filter)
	{
		var detected = snapshot.Devices.Where(device => !device.Hidden).ToList();
		var known = detected.Select(device => device.Id).ToHashSet(StringComparer.Ordinal);
		return
		[
			.. detected.Select(device => UiOption.Of(device.Id, device.DisplayName)),
			.. filter.DeviceIds.Where(id => !known.Contains(id)).Select(id => UiOption.Of(id, Strings.Config.DeviceAbsent(id)))
		];
	}

	// The flows as stored: an array, or a JSON string holding one. Anything else reads as none.
	private static JsonElement ReadFlows(JsonElement data)
	{
		if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("flows", out var flows))
		{
			return _emptyArray;
		}

		if (flows.ValueKind == JsonValueKind.Array)
		{
			return flows;
		}

		if (flows.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(flows.GetString()))
		{
			return _emptyArray;
		}

		try
		{
			using var document = JsonDocument.Parse(flows.GetString()!);
			return document.RootElement.ValueKind == JsonValueKind.Array ? document.RootElement.Clone() : _emptyArray;
		}
		catch (JsonException)
		{
			return _emptyArray;
		}
	}
}
