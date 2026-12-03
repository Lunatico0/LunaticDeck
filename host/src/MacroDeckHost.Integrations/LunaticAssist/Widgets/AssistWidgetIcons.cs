using MacroDeck.Sdk.Ui;
using MacroDeck.Ui.Model.Resources;

namespace MacroDeckHost.Integrations.LunaticAssist.Widgets;

// The Lunatic Assist icon the avatar draws. It is a bundled brand asset (Icons/widget/assist.svg), so it keeps its own colors.
internal static class AssistWidgetIcons
{
	public const string IconFolder = "widget";

	public const string IconName = "assist";

	// Null when there is no registry yet or the icon cannot be served: the avatar then keeps its ring and draws no image.
	public static async Task<UiResource?> ResolveAsync(IUiResourceRegistry? resources, CancellationToken cancellationToken)
	{
		if (resources is null)
		{
			return null;
		}

		try
		{
			return await resources.GetPluginIconAsync(IconFolder, IconName, cancellationToken).ConfigureAwait(false);
		}
		catch (UiResourceException)
		{
			return null;
		}
	}
}
