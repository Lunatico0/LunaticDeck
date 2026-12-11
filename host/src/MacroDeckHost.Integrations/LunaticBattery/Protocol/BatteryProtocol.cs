using System.Globalization;
using System.Text.Json;
using MacroDeckHost.Integrations.LunaticBattery.Models;

namespace MacroDeckHost.Integrations.LunaticBattery.Protocol;

// Reads one line from the pipe defensively. Only {"type":"snapshot","version":1,"devices":[...]} counts: any
// other type or version, or a line that is not JSON, gives null and is ignored. A device without id or
// displayName (or with only spaces) is dropped, and so is a repeated id; every other field falls back to a safe value.
internal static class BatteryProtocol
{
	public const int Version = 1;

	private const int MaxSegments = 8;

	public static BatterySnapshot? Parse(string line)
	{
		if (string.IsNullOrWhiteSpace(line))
		{
			return null;
		}

		try
		{
			using var document = JsonDocument.Parse(line);
			return ReadSnapshot(document.RootElement);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static BatterySnapshot? ReadSnapshot(JsonElement root)
	{
		if (root.ValueKind != JsonValueKind.Object
			|| String(root, "type") != "snapshot"
			|| Int(root, "version") != Version
			|| !root.TryGetProperty("devices", out var devices)
			|| devices.ValueKind != JsonValueKind.Array)
		{
			return null;
		}

		var list = new List<LunaticBatteryDevice>();
		var seen = new HashSet<string>(StringComparer.Ordinal);
		foreach (var element in devices.EnumerateArray())
		{
			if (ReadDevice(element) is { } device && seen.Add(device.Id))
			{
				list.Add(device);
			}
		}

		return new BatterySnapshot(true, list);
	}

	private static LunaticBatteryDevice? ReadDevice(JsonElement element)
	{
		if (element.ValueKind != JsonValueKind.Object
			|| String(element, "id") is not { } id
			|| String(element, "displayName") is not { } name
			|| string.IsNullOrWhiteSpace(id)
			|| string.IsNullOrWhiteSpace(name))
		{
			return null;
		}

		var percent = Int(element, "percent") is { } value && value is >= 0 and <= 100 ? value : (int?)null;

		return new LunaticBatteryDevice(
			id,
			name,
			Enum(element, "kind", DeviceKind.Other),
			percent,
			Enum(element, "charge", DeviceCharge.Unknown),
			Enum(element, "level", DeviceLevel.Unknown),
			Math.Clamp(Int(element, "litSegments") ?? 0, 0, MaxSegments),
			Int(element, "lowThreshold"),
			Bool(element, "pinned"),
			Bool(element, "hidden"),
			Time(element, "lastReadAt"));
	}

	private static string? String(JsonElement element, string name)
	{
		return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
			? value.GetString()
			: null;
	}

	private static int? Int(JsonElement element, string name)
	{
		return element.TryGetProperty(name, out var value)
			&& value.ValueKind == JsonValueKind.Number
			&& value.TryGetInt32(out var number)
				? number
				: null;
	}

	// An ISO 8601 time as Lunatic Battery writes it (UTC); anything else reads as none.
	private static DateTimeOffset? Time(JsonElement element, string name)
	{
		return String(element, name) is { } text
			&& DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
				? time
				: null;
	}

	private static bool Bool(JsonElement element, string name)
	{
		return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
	}

	// Only the exact names Lunatic Battery documents; a number or an unknown word gives the fallback.
	private static T Enum<T>(JsonElement element, string name, T fallback)
		where T : struct, Enum
	{
		return String(element, name) is { } text
			&& global::System.Enum.TryParse<T>(text, false, out var parsed)
			&& global::System.Enum.IsDefined(parsed)
			&& !int.TryParse(text, out _)
				? parsed
				: fallback;
	}
}
