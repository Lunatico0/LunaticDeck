using System.Globalization;

namespace MacroDeckHost.Integrations.LunaticSonar.Models;

// Sonar speaks levels from 0 to 1; the deck speaks whole percents from 0 to 100.
internal static class SonarPercent
{
	public const int Min = 0;
	public const int Max = 100;

	public static int ToPercent(double level)
	{
		if (!double.IsFinite(level))
		{
			return Min;
		}

		return Math.Clamp((int)Math.Round(level * 100, MidpointRounding.AwayFromZero), Min, Max);
	}

	public static double ToLevel(int percent)
	{
		return Math.Clamp(percent, Min, Max) / 100.0;
	}

	public static bool TryRead(object? value, out int percent)
	{
		var number = value switch
		{
			double d => d,
			float f => f,
			int i => i,
			long l => l,
			decimal m => (double)m,
			string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) => parsed,
			_ => double.NaN
		};

		if (!double.IsFinite(number))
		{
			percent = 0;
			return false;
		}

		percent = (int)Math.Clamp(Math.Round(number, MidpointRounding.AwayFromZero), Min, Max);
		return true;
	}
}
