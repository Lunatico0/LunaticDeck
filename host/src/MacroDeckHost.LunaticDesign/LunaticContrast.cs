using System.Globalization;

namespace MacroDeckHost.LunaticDesign;

/// <summary>
/// WCAG 2 contrast between two sRGB colors, as a pure function so a widget can warn the user and a test can pin
/// known values. Reads #rrggbb (or #rrggbbaa, the alpha is ignored); anything else has no ratio.
/// </summary>
public static class LunaticContrast
{
	/// <summary>The smallest ratio WCAG AA accepts for normal text.</summary>
	public const double MinimumForText = 4.5;

	/// <summary>The ratio of the lighter color to the darker one, from 1 to 21, or null when either is not a color.</summary>
	public static double? Ratio(string? foreground, string? background)
	{
		if (Luminance(foreground) is not { } first || Luminance(background) is not { } second)
		{
			return null;
		}

		var (light, dark) = first >= second ? (first, second) : (second, first);
		return (light + 0.05) / (dark + 0.05);
	}

	/// <summary>False only when both colors are valid and their ratio is under <see cref="MinimumForText" />.</summary>
	public static bool IsReadable(string? foreground, string? background)
	{
		return Ratio(foreground, background) is not { } ratio || ratio >= MinimumForText;
	}

	/// <summary>The WCAG relative luminance of a #rrggbb or #rrggbbaa color, or null when it is not one.</summary>
	public static double? Luminance(string? color)
	{
		if (color is not { Length: 7 or 9 } || color[0] != '#'
			|| !int.TryParse(color.AsSpan(1, 6), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
		{
			return null;
		}

		return 0.2126 * Linear(rgb >> 16 & 0xff) + 0.7152 * Linear(rgb >> 8 & 0xff) + 0.0722 * Linear(rgb & 0xff);
	}

	private static double Linear(int channel)
	{
		var value = channel / 255d;
		return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
	}
}
