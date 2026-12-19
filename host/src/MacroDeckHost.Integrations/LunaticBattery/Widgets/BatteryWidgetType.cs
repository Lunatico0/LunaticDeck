using MacroDeckHost.Integrations.LunaticBattery.Actions;
using MacroDeck.Sdk.Widgets;
using MacroDeckHost.Integrations.LunaticBattery.Widgets;
using Strings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticBattery.Widget;

namespace MacroDeckHost.Integrations.LunaticBattery.Widgets;

public static class BatteryWidgetType
{
	public const string OwnerId = LunaticBatteryIntegration.IntegrationId;

	public const string LocalId = "battery";

	public const string QualifiedId = OwnerId + "::" + LocalId;

	// The devices to show, by the stable id Lunatic Battery gives each one. Empty or missing means all.
	public const string DevicesKey = "devices";

	// The most devices to draw. Missing or 0 means no limit.
	public const string MaxDevicesKey = "maxDevices";

	// Free-form beyond these keys on purpose: the border and the user's flows live beside them.
	private const string DataSchema = """
		{"type":"object","properties":{"devices":{"type":"array","items":{"type":"string"}},"maxDevices":{"type":"integer","minimum":0,"maximum":12},"flows":{"type":["string","array"]},"style":{"type":"string"},"sort":{"type":"string"},"deviceId":{"type":"string"},"showName":{"type":"boolean"}}}
		""";

	internal static WidgetTypeDescriptor Descriptor()
	{
		return new WidgetTypeDescriptor(LocalId, Strings.Name(), Strings.Description(), null, DataSchema, true)
		{
			SupportsFlows = true,
			AppearanceProperties =
			[
				WidgetAppearanceProperty.BackgroundColor, WidgetAppearanceProperty.Label, WidgetAppearanceProperty.LabelColor,
				WidgetAppearanceProperty.Font, WidgetAppearanceProperty.AccentColor, WidgetAppearanceProperty.IconColor
			],
			// A tap with no action of the user's opens the battery list on the client that tapped.
			DefaultShortPressAction = new WidgetDefaultAction(ShowDevicesActionDefinition.ActionId)
		};
	}
}
