using System.Text.Json;
using MacroDeck.Ui.Config;
using MacroDeckHost.Integrations.LunaticShared;
using MacroDeckHost.Integrations.Ui;

namespace MacroDeckHost.Integrations.LunaticAssist.Widgets;

// How the widget draws its text. Current is what it drew before the styles existed.
internal enum AssistWidgetStyle
{
	Current,

	LargeText,

	AutoFit
}

// Everything the editor stores about how the widget looks, read the tolerant way: a missing, unknown or wrongly
// typed value is the default, so a widget saved by an older version, or edited by hand, never fails to draw.
internal sealed record AssistWidgetLook
{
	public const string StyleKey = "style";

	public const string CurrentValue = "current";

	public const string LargeTextValue = "largeText";

	public const string AutoFitValue = "autoFit";

	public static AssistWidgetLook Default { get; } = new();

	public AssistWidgetStyle Style { get; init; }

	// #rrggbb, #rrggbbaa or the literal "transparent"; null paints nothing and leaves the tile as it is.
	public string? BackgroundColor { get; init; }

	public string? LabelColor { get; init; }

	// #rrggbb: the tint of an image has no alpha.
	public string? IconColor { get; init; }

	public string? FontFaceId { get; init; }

	// Replaces the title (or the state word, or the short name) of the style.
	public string? Label { get; init; }

	// 1 is the style's own size.
	public double FontScale { get; init; } = 1;

	// The color of the text: the user's, else one that reads on the user's background, else null (the theme's).
	public string? Ink => LabelColor ?? LunaticWidgetText.InkOn(BackgroundColor);

	public static string ValueOf(AssistWidgetStyle style)
	{
		return style switch
		{
			AssistWidgetStyle.LargeText => LargeTextValue,
			AssistWidgetStyle.AutoFit => AutoFitValue,
			_ => CurrentValue
		};
	}

	public static AssistWidgetLook Parse(JsonElement data)
	{
		var values = UiWidgetAppearance.Read(data);

		return new AssistWidgetLook
		{
			Style = ReadStyle(data),
			BackgroundColor = WidgetBackgroundColor.Normalize(values.BackgroundColor),
			LabelColor = WidgetBackgroundColor.NormalizeColor(values.LabelColor),
			IconColor = WidgetBackgroundColor.NormalizeColor(values.IconColor) is { } icon ? icon[..7] : null,
			FontFaceId = values.FontFaceId is { Length: > 0 } face ? face : null,
			Label = values.Label?.Trim() is { Length: > 0 } label ? label : null,
			FontScale = LunaticWidgetText.FontScale(values.FontSize)
		};
	}

	private static AssistWidgetStyle ReadStyle(JsonElement data)
	{
		var raw = data.ValueKind == JsonValueKind.Object
			&& data.TryGetProperty(StyleKey, out var value)
			&& value.ValueKind == JsonValueKind.String
				? value.GetString()
				: null;

		return raw switch
		{
			LargeTextValue => AssistWidgetStyle.LargeText,
			AutoFitValue => AssistWidgetStyle.AutoFit,
			_ => AssistWidgetStyle.Current
		};
	}
}
