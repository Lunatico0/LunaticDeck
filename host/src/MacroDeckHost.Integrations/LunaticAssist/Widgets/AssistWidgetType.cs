using MacroDeck.Sdk.Widgets;
using Strings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticAssist.Widget;

namespace MacroDeckHost.Integrations.LunaticAssist.Widgets;

public static class AssistWidgetType
{
	public const string OwnerId = LunaticAssistIntegration.IntegrationId;

	public const string LocalId = "assist";

	public const string QualifiedId = OwnerId + "::" + LocalId;

	// Free-form on purpose: the border, the appearance values and the user's flows live beside the keys the widget reads itself.
	private const string DataSchema =
		"""{"type":"object","properties":{"flows":{"type":["string","array"]},"style":{"type":"string"}}}""";

	internal static WidgetTypeDescriptor Descriptor()
	{
		return new WidgetTypeDescriptor(LocalId, Strings.Name(), Strings.Description(), null, DataSchema, true)
		{
			SupportsFlows = true,
			AppearanceProperties =
			[
				WidgetAppearanceProperty.BackgroundColor, WidgetAppearanceProperty.Label, WidgetAppearanceProperty.LabelColor,
				WidgetAppearanceProperty.Font, WidgetAppearanceProperty.IconColor
			]
		};
	}
}
