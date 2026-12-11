using System.Text.Json;
using MacroDeck.Localization;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.Ui;
using MacroDeckHost.Integrations.LunaticBattery.Widgets;
using Strings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticBattery.Devices;

namespace MacroDeckHost.Integrations.LunaticBattery.Actions;

// "View batteries": opens the list of every device Lunatic Battery detected on the client that tapped. It shows
// something and asks nothing, so it finishes as soon as the modal is open.
internal sealed class ShowDevicesActionDefinition : IActionDefinition
{
	public const string ActionId = "show-devices";

	public string Id => ActionId;

	public LocalizedText Name => Strings.ActionName();

	public LocalizedText Description => Strings.ActionDescription();

	public IReadOnlyList<ActionParameter> Parameters { get; } = [];

	public IActionExecutor CreateExecutor()
	{
		return new Executor();
	}

	private sealed class Executor : IActionExecutor
	{
		public async Task<ActionResult> ExecuteAsync(ActionExecutionContext context)
		{
			ArgumentNullException.ThrowIfNull(context);

			if (context.Ui is null)
			{
				// A run with nobody to show a list to is not a failure.
				return ActionResult.Success();
			}

			await context.Ui.ShowModalAsync(context.OriginClientId,
					new ModalDefinition
					{
						ViewId = BatteryUiProvider.DevicesViewId,
						Title = Strings.Title(),
						Data = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
					},
					context.CancellationToken)
				.ConfigureAwait(false);

			return ActionResult.Success();
		}
	}
}
