using System.Globalization;
using MacroDeck.Ui.Components;
using MacroDeckHost.LunaticDesign;

namespace MacroDeckHost.Integrations.LunaticShared;

// What the Lunatic widgets share to let the user's Appearance values reach their text: the size scale the
// Appearance "Size (%)" field means, and an ink that reads on a background the user picked.
internal static class LunaticWidgetText
{
	public const double MinFontPercent = 50;

	public const double MaxFontPercent = 300;

	// A background this transparent is mostly the tile behind it, so the theme's own text colors decide.
	private const int MinOpaqueAlpha = 0x80;

	// WCAG relative luminance above which the dark ink has more contrast than the light one.
	private const double DarkInkAbove = 0.179;

	// The factor the "Size (%)" field stands for: 100 is the style's own size, absent or not above zero is 100.
	public static double FontScale(double? percent)
	{
		return percent is > 0 and var value
			? Math.Clamp(Math.Round(value), MinFontPercent, MaxFontPercent) / 100
			: 1;
	}

	// Basis and cap grow together, so the text keeps its proportions to the widget whatever the factor.
	public static UiLength Scale(UiLength length, double factor)
	{
		ArgumentNullException.ThrowIfNull(length);

		return factor == 1
			? length
			: length with
			{
				Basis = length.Basis * factor,
				MaxOfCross = length.MaxOfCross * factor,
				MaxOfCell = length.MaxOfCell * factor,
				ParentFraction = length.ParentFraction * factor
			};
	}

	public static UiSize Scale(UiSize size, double factor)
	{
		return factor == 1 || !size.TryEvaluate(out var length) ? size : Scale(length, factor);
	}

	// The palette ink that reads best on a normalized background (#rrggbb or #rrggbbaa), or null when the theme's
	// own colors should decide: no background, transparent, or one too faint to matter.
	public static string? InkOn(string? background)
	{
		if (background is not { Length: 7 or 9 } || background[0] != '#'
			|| !int.TryParse(background.AsSpan(1, 6), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
		{
			return null;
		}

		if (background.Length == 9
			&& int.TryParse(background.AsSpan(7, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var alpha)
			&& alpha < MinOpaqueAlpha)
		{
			return null;
		}

		var luminance = 0.2126 * Linear(rgb >> 16 & 0xff) + 0.7152 * Linear(rgb >> 8 & 0xff) + 0.0722 * Linear(rgb & 0xff);
		return luminance > DarkInkAbove ? LunaticPalette.OnBrand : LunaticPalette.Ink;
	}

	private static double Linear(int channel)
	{
		var value = channel / 255d;
		return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
	}
}
