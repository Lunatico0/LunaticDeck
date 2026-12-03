using MacroDeck.Sdk.Widgets;
using Strings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticAssist.Widget;

namespace MacroDeckHost.Integrations.LunaticAssist.Widgets;

public static class AssistWidgetType
{
	public const string OwnerId = LunaticAssistIntegration.IntegrationId;

	public const string LocalId = "assist";

	public const string QualifiedId = OwnerId + "::" + LocalId;

	internal static WidgetTypeDescriptor Descriptor()
	{
		return new WidgetTypeDescriptor(LocalId, Strings.Name(), Strings.Description());
	}
}
