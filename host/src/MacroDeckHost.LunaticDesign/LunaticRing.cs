using System.Globalization;

namespace MacroDeckHost.LunaticDesign;

/// <summary>The level of a battery as the ring draws it.</summary>
public enum LunaticRingLevel
{
	High,
	Medium,
	Low,
	Charging,
	Unknown
}

/// <summary>
/// The 8-segment battery ring of Lunatic Console: its geometry, how many segments a percent lights and the
/// color of each level (lunatic/docs/08-lunatic-battery.md). The deck widget and the rest screen draw the same ring.
/// </summary>
public static class LunaticRing
{
	public const int Segments = 8;

	/// <summary>A device's own low threshold when it reports none.</summary>
	public const int DefaultLowThreshold = 20;

	/// <summary>The highest percent that still reads as medium.</summary>
	public const int MediumLimit = 50;

	// Each segment leaves this many degrees of gap on each side, so the 8 read as separate marks.
	private const double SegmentGap = 3;
	private const double OuterRadius = 0.5;
	private const double InnerRadius = 0.36;

	/// <summary>How many segments a percent lights: ceil(percent x 8 / 100), between 0 and 8.</summary>
	public static int LitSegments(int percent)
	{
		return Math.Clamp((int)Math.Ceiling(percent * Segments / 100d), 0, Segments);
	}

	/// <summary>Low at or under the threshold, medium up to 50, high above; charging and unknown apart.</summary>
	public static LunaticRingLevel LevelOf(int? percent, bool charging, int lowThreshold = DefaultLowThreshold)
	{
		if (percent is not { } value)
		{
			return LunaticRingLevel.Unknown;
		}

		if (charging)
		{
			return LunaticRingLevel.Charging;
		}

		if (value <= lowThreshold)
		{
			return LunaticRingLevel.Low;
		}

		return value <= MediumLimit ? LunaticRingLevel.Medium : LunaticRingLevel.High;
	}

	public static string ColorOf(LunaticRingLevel level)
	{
		return level switch
		{
			LunaticRingLevel.High => LunaticPalette.Success,
			LunaticRingLevel.Medium => LunaticPalette.Warning,
			LunaticRingLevel.Low => LunaticPalette.Danger,
			LunaticRingLevel.Charging => LunaticPalette.Info,
			_ => LunaticPalette.InkMuted
		};
	}

	/// <summary>Segment <paramref name="index" /> (0 at 12 o'clock, clockwise) as a closed band between the outer
	/// and the inner circle, in the 0..1 box of a path shape.</summary>
	public static string SegmentPath(int index)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(index);
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Segments);

		var step = 360d / Segments;
		var from = index * step + SegmentGap;
		var to = (index + 1) * step - SegmentGap;
		var outer = Number(OuterRadius);
		var inner = Number(InnerRadius);

		return $"M{Point(from, OuterRadius)} A{outer} {outer} 0 0 1 {Point(to, OuterRadius)} "
			+ $"L{Point(to, InnerRadius)} A{inner} {inner} 0 0 0 {Point(from, InnerRadius)} Z";
	}

	private static string Point(double degrees, double radius)
	{
		var radians = degrees * Math.PI / 180d;
		return Number(0.5 + radius * Math.Sin(radians)) + " " + Number(0.5 - radius * Math.Cos(radians));
	}

	private static string Number(double value)
	{
		return Math.Clamp(Math.Round(value, 4), 0d, 1d).ToString("0.####", CultureInfo.InvariantCulture);
	}
}
