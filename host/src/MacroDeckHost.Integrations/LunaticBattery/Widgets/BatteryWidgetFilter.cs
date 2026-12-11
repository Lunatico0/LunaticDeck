using System.Text.Json;

namespace MacroDeckHost.Integrations.LunaticBattery.Widgets;

// What the user chose in the widget's editor: which devices to show (by the stable id Lunatic Battery gives
// each one; empty means every visible device) and the most to draw (null means no limit).
internal sealed record BatteryWidgetFilter(IReadOnlyList<string> DeviceIds, int? Max)
{
	public const int MaxLimit = 12;

	public static BatteryWidgetFilter None { get; } = new([], null);

	// Reads the widget's stored data; a missing, empty or malformed value reads as "no choice".
	public static BatteryWidgetFilter Parse(JsonElement data)
	{
		if (data.ValueKind != JsonValueKind.Object)
		{
			return None;
		}

		return new BatteryWidgetFilter(ReadIds(data), ReadMax(data));
	}

	private static List<string> ReadIds(JsonElement data)
	{
		if (!data.TryGetProperty(BatteryWidgetType.DevicesKey, out var devices) || devices.ValueKind != JsonValueKind.Array)
		{
			return [];
		}

		return [.. devices.EnumerateArray()
			.Where(device => device.ValueKind == JsonValueKind.String)
			.Select(device => device.GetString())
			.OfType<string>()
			.Where(id => id.Length > 0)
			.Distinct(StringComparer.Ordinal)];
	}

	private static int? ReadMax(JsonElement data)
	{
		if (!data.TryGetProperty(BatteryWidgetType.MaxDevicesKey, out var max)
			|| max.ValueKind != JsonValueKind.Number
			|| !max.TryGetDouble(out var value)
			|| value < 1)
		{
			return null;
		}

		return (int)Math.Min(Math.Floor(value), MaxLimit);
	}
}
