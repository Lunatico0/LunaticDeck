using System.Globalization;
using MacroDeck.Localization;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Runtime;
using MacroDeckHost.Integrations.LunaticBattery.Models;
using MacroDeckHost.LunaticDesign;
using DeviceStrings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticBattery.Devices;
using Errors = MacroDeckHost.Localization.AppStrings.Integrations.LunaticBattery.Errors;
using WidgetStrings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticBattery.Widget;

namespace MacroDeckHost.Integrations.LunaticBattery.Widgets;

// The list "View batteries" opens: every device Lunatic Battery detected (the ones hidden there stay hidden),
// as it was when the list opened. Built once; nothing in it updates and nothing in it ticks.
internal static class BatteryDevicesView
{
	// Dialog lengths are fractions of the dialog's smaller side.
	private const double Padding = 0.04;
	private const double Gap = 0.03;

	public static UiElement Build(BatterySnapshot snapshot)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		if (!snapshot.IsOpen)
		{
			return Message(Errors.NotOpen(), Errors.NotOpenHow());
		}

		var devices = snapshot.Devices.Where(device => !device.Hidden).ToList();
		if (devices.Count == 0)
		{
			return Message(DeviceStrings.None(), null);
		}

		// A list, not a stack: a dialog does not scroll a stack, and many devices can outgrow its box.
		return new UiList
		{
			Key = "battery-devices",
			Gap = UiSize.FromBasis(Gap),
			Fill = true,
			Children = [.. devices.Select((device, index) => (UiElement)Row(device, index))]
		};
	}

	private static UiStack Message(LocalizedText what, LocalizedText? how)
	{
		List<UiElement> lines = [new UiTextRun { Key = "what", Text = what, Size = 0.06, Role = UiComponentTextRoles.Secondary }];
		if (how is { } hint)
		{
			lines.Add(new UiTextRun { Key = "how", Text = hint, Size = 0.05, Role = UiComponentTextRoles.Secondary });
		}

		return new UiStack
		{
			Key = "message",
			Direction = UiComponentDirections.Vertical,
			Justify = UiComponentJustify.Center,
			Align = UiComponentAlignments.Center,
			Padding = Padding,
			Gap = Gap,
			Fill = true,
			Children = lines
		};
	}

	private static UiStack Row(LunaticBatteryDevice device, int index)
	{
		var low = device.Level == DeviceLevel.Low;
		var kindColor = low ? LunaticPalette.Danger : LunaticPalette.InkMuted;

		// The state is always said in words as well as drawn: charging has the bolt and the word, low has the word.
		List<UiElement> lines =
		[
			new UiTextRun { Key = $"d{index}name", Text = UiText.Of(device.DisplayName), Size = 0.055, MaxLines = 1 }
		];

		if (device.Charge == DeviceCharge.Charging)
		{
			lines.Add(new UiStack
			{
				Key = $"d{index}charging",
				Direction = UiComponentDirections.Horizontal,
				Align = UiComponentAlignments.Center,
				Gap = 0.01,
				Children =
				[
					new UiIcon { Key = $"d{index}bolt", Icon = UiIcons.Zap, Size = 0.05, Color = UiValue.Of(LunaticPalette.Info) },
					new UiTextRun
					{
						Key = $"d{index}chargingText",
						Text = DeviceStrings.Charging(),
						Size = 0.045,
						Role = UiComponentTextRoles.Secondary
					}
				]
			});
		}

		if (low)
		{
			lines.Add(new UiTextRun
			{
				Key = $"d{index}low",
				Text = DeviceStrings.Low(),
				Size = 0.045,
				Color = UiValue.Of(LunaticPalette.Danger)
			});
		}

		lines.Add(new UiTextRun
		{
			Key = $"d{index}read",
			Text = device.LastReadAt is { } read
				? DeviceStrings.LastRead(read.ToLocalTime().ToString("g", CultureInfo.CurrentCulture))
				: DeviceStrings.NoReading(),
			Size = 0.04,
			Role = UiComponentTextRoles.Secondary
		});

		return new UiStack
		{
			Key = $"d{index}",
			Direction = UiComponentDirections.Horizontal,
			Align = UiComponentAlignments.Center,
			Gap = Gap,
			Children =
			[
				new UiIcon
				{
					Key = $"d{index}kind",
					Icon = UiValue.Of(BatteryWidgetView.KindIcon(device.Kind)),
					Size = 0.08,
					Color = UiValue.Of(kindColor),
					RequiredComponentVersion = BatteryWidgetView.IconVersion,
					Fallback = new UiIcon
					{
						Key = $"d{index}kindFallback",
						Icon = UiValue.Of(BatteryWidgetView.FallbackKindIcon(device.Kind)),
						Size = 0.08,
						Color = UiValue.Of(kindColor)
					}
				},
				new UiStack
				{
					Key = $"d{index}text",
					Direction = UiComponentDirections.Vertical,
					Gap = 0.008,
					Children = lines
				},
				new UiTextRun
				{
					Key = $"d{index}percent",
					Text = device.Percent is { } percent
						? WidgetStrings.PercentValue(percent.ToString(CultureInfo.InvariantCulture))
						: WidgetStrings.NoPercent(),
					Size = 0.07
				}
			]
		};
	}
}
