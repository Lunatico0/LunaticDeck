using System.Text.Json;
using MacroDeck.Ui.Config;
using MacroDeckHost.Integrations.Ui;

namespace MacroDeckHost.Integrations.LunaticBattery.Widgets;

// How the widget draws its devices. Current is what it drew before the styles existed.
internal enum BatteryWidgetStyle
{
	Current,

	BigNumbers,

	BarList,

	SingleRing
}

// The order of the bar list: the display order (pinned first), or the lowest charge first.
internal enum BatteryWidgetSort
{
	Pinned,

	Lowest
}

// Everything the editor stores about how the widget looks, read the tolerant way: a missing, unknown or wrongly
// typed value is the default, so a widget saved by an older version, or edited by hand, never fails to draw.
internal sealed record BatteryWidgetLook
{
	public const string StyleKey = "style";

	public const string SortKey = "sort";

	public const string DeviceIdKey = "deviceId";

	public const string ShowNameKey = "showName";

	public const string CurrentValue = "current";

	public const string BigNumbersValue = "bigNumbers";

	public const string BarListValue = "barList";

	public const string SingleRingValue = "singleRing";

	public const string PinnedValue = "pinned";

	public const string LowestValue = "lowest";

	public static BatteryWidgetLook Default { get; } = new();

	public BatteryWidgetStyle Style { get; init; }

	public BatteryWidgetSort Sort { get; init; }

	// The device the single ring draws; null is the first pinned one, or else the lowest.
	public string? DeviceId { get; init; }

	// Whether the big numbers carry the device name below.
	public bool ShowName { get; init; } = true;

	// #rrggbb, #rrggbbaa or the literal "transparent"; null paints nothing and leaves the tile as it is.
	public string? BackgroundColor { get; init; }

	public string? LabelColor { get; init; }

	// #rrggbb: the tint of an image has no alpha.
	public string? IconColor { get; init; }

	// The ring or the bar of a device that is neither low nor charging.
	public string? AccentColor { get; init; }

	public string? FontFaceId { get; init; }

	// A title above the devices, or the name of the single ring.
	public string? Label { get; init; }

	// 1 is the style's own size.
	public double FontScale { get; init; } = 1;

	// The color of the text: the user's, else one that reads on the user's background, else null (the theme's).
	public string? Ink => LabelColor ?? LunaticWidgetText.InkOn(BackgroundColor);

	public static string ValueOf(BatteryWidgetStyle style)
	{
		return style switch
		{
			BatteryWidgetStyle.BigNumbers => BigNumbersValue,
			BatteryWidgetStyle.BarList => BarListValue,
			BatteryWidgetStyle.SingleRing => SingleRingValue,
			_ => CurrentValue
		};
	}

	public static string ValueOf(BatteryWidgetSort sort)
	{
		return sort == BatteryWidgetSort.Lowest ? LowestValue : PinnedValue;
	}

	public static BatteryWidgetLook Parse(JsonElement data)
	{
		var values = UiWidgetAppearance.Read(data);

		return new BatteryWidgetLook
		{
			Style = ReadString(data, StyleKey) switch
			{
				BigNumbersValue => BatteryWidgetStyle.BigNumbers,
				BarListValue => BatteryWidgetStyle.BarList,
				SingleRingValue => BatteryWidgetStyle.SingleRing,
				_ => BatteryWidgetStyle.Current
			},
			Sort = ReadString(data, SortKey) == LowestValue ? BatteryWidgetSort.Lowest : BatteryWidgetSort.Pinned,
			DeviceId = ReadString(data, DeviceIdKey) is { } id && !string.IsNullOrWhiteSpace(id) ? id : null,
			ShowName = !(data.ValueKind == JsonValueKind.Object
				&& data.TryGetProperty(ShowNameKey, out var show)
				&& show.ValueKind == JsonValueKind.False),
			BackgroundColor = WidgetBackgroundColor.Normalize(values.BackgroundColor),
			LabelColor = WidgetBackgroundColor.NormalizeColor(values.LabelColor),
			IconColor = WidgetBackgroundColor.NormalizeColor(values.IconColor) is { } icon ? icon[..7] : null,
			AccentColor = WidgetBackgroundColor.NormalizeColor(values.AccentColor) is { } accent ? accent[..7] : null,
			FontFaceId = values.FontFaceId is { Length: > 0 } face ? face : null,
			Label = values.Label?.Trim() is { Length: > 0 } label ? label : null,
			FontScale = LunaticWidgetText.FontScale(values.FontSize)
		};
	}

	// The single ring draws the device the user chose, whatever the devices list says; every other style
	// keeps the user's filter.
	public BatteryWidgetFilter FilterFor(BatteryWidgetFilter filter)
	{
		ArgumentNullException.ThrowIfNull(filter);

		return Style == BatteryWidgetStyle.SingleRing && DeviceId is { } id ? new BatteryWidgetFilter([id], null) : filter;
	}

	private static string? ReadString(JsonElement data, string key)
	{
		return data.ValueKind == JsonValueKind.Object
			&& data.TryGetProperty(key, out var value)
			&& value.ValueKind == JsonValueKind.String
				? value.GetString()
				: null;
	}
}
