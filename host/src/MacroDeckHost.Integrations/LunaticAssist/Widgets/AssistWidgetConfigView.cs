using System.Text.Json;
using MacroDeck.Ui.Config;
using MacroDeck.Ui.Config.Options;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Runtime;
using Strings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticAssist.Widget;

namespace MacroDeckHost.Integrations.LunaticAssist.Widgets;

// The editor's view of the Assist widget: the text style, the shared Appearance section, and the actions list
// every deck button has. The 1x1 has no buttons, so a tap runs the user's flow; the quick reply buttons of the
// bigger sizes keep sending the reply, and a tap outside them runs the flow only if the user set one.
internal static class AssistWidgetConfigView
{
	private static readonly JsonElement _emptyArray = JsonDocument.Parse("[]").RootElement.Clone();

	public static UiElement Build(JsonElement data)
	{
		var flows = new UiState<JsonElement>(ReadFlows(data));
		var look = AssistWidgetLook.Parse(data);
		var style = new UiState<string>(AssistWidgetLook.ValueOf(look.Style));
		var pillFill = new UiState<string>(look.PillFill ?? string.Empty);
		var pillInk = new UiState<string>(look.PillInk ?? string.Empty);

		return new UiWidgetConfiguration
		{
			Key = "root",
			Properties = new UiWidgetProperties
			{
				Key = "properties",
				Children =
				[
					new UiHeading { Key = "heading", Text = Strings.Name() },
					new UiChoiceInput
					{
						Key = AssistWidgetLook.StyleKey,
						Label = Strings.Config.Style(),
						Description = Strings.Config.StyleDescription(),
						Binding = Bind.To(style),
						Options = UiValue.Of<IReadOnlyList<UiOption>>([
							UiOption.Of(AssistWidgetLook.CurrentValue, Strings.Config.StyleCurrent()),
							UiOption.Of(AssistWidgetLook.LargeTextValue, Strings.Config.StyleLargeText()),
							UiOption.Of(AssistWidgetLook.AutoFitValue, Strings.Config.StyleAutoFit())
						])
					},
					new UiColorInput
					{
						Key = AssistWidgetLook.PillFillKey,
						Label = Strings.Config.PillFill(),
						Description = Strings.Config.PillFillDescription(),
						Binding = Bind.To(pillFill),
						SupportsReset = true
					},
					new UiColorInput
					{
						Key = AssistWidgetLook.PillInkKey,
						Label = Strings.Config.PillInk(),
						Description = Strings.Config.PillInkDescription(),
						Binding = Bind.To(pillInk),
						SupportsReset = true
					},
					new UiWhen
					{
						Key = "pillContrast",
						Condition = () => AssistWidgetLook.IsPillContrastLow(pillFill.Value, pillInk.Value),
						Content = () => new UiBanner
						{
							Key = "pillContrastWarning", Severity = "warning", Text = Strings.Config.PillContrastLow()
						}
					},
					UiWidgetAppearance.Section(data,
						UiWidgetAppearanceFields.Border
						| UiWidgetAppearanceFields.BackgroundColor
						| UiWidgetAppearanceFields.TransparentBackground
						| UiWidgetAppearanceFields.Label
						| UiWidgetAppearanceFields.LabelColor
						| UiWidgetAppearanceFields.Font
						| UiWidgetAppearanceFields.IconColor)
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
