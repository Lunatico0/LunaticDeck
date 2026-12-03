using MacroDeck.Sdk.Widgets;
using Strings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticBattery.Widget;

namespace MacroDeckHost.Integrations.LunaticBattery.Widgets;

public static class BatteryWidgetType
{
	public const string OwnerId = LunaticBatteryIntegration.IntegrationId;

	public const string LocalId = "battery";

	public const string QualifiedId = OwnerId + "::" + LocalId;

	internal static WidgetTypeDescriptor Descriptor()
	{
		return new WidgetTypeDescriptor(LocalId, Strings.Name(), Strings.Description());
	}
}
