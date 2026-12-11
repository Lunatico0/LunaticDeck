using System.Text.Json;
using MacroDeck.Ui.Config;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Runtime;
using Strings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticAssist.Widget;

namespace MacroDeckHost.Integrations.LunaticAssist.Widgets;

// The editor's view of the Assist widget: the border, and the actions list every deck button has. The 1x1
// has no buttons, so a tap runs the user's flow; the quick reply buttons of the bigger sizes keep sending
// the reply, and a tap outside them runs the flow only if the user set one.
internal static class AssistWidgetConfigView
{
	private static readonly JsonElement _emptyArray = JsonDocument.Parse("[]").RootElement.Clone();

	public static UiElement Build(JsonElement data)
	{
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

	// The flows as stored: an array, or a JSON string holding one. Anything else reads as none.
	internal static JsonElement ReadFlows(JsonElement data)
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
