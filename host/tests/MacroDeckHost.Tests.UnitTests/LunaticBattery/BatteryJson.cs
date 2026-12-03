using System.Text.Json;

namespace MacroDeckHost.Tests.UnitTests.LunaticBattery;

// Builds the lines Lunatic Battery writes to its pipe.
internal static class BatteryJson
{
	public static string Device(
		string id,
		string name,
		int? percent,
		string kind = "Mouse",
		string level = "High",
		int lit = 7,
		string charge = "Discharging",
		bool pinned = false,
		bool hidden = false)
	{
		return JsonSerializer.Serialize(new Dictionary<string, object?>
		{
			["id"] = id,
			["displayName"] = name,
			["kind"] = kind,
			["percent"] = percent,
			["charge"] = charge,
			["level"] = level,
			["litSegments"] = lit,
			["lowThreshold"] = 20,
			["pinned"] = pinned,
			["hidden"] = hidden,
			["lastReadAt"] = "2026-11-28T15:40:12Z"
		});
	}

	public static string Snapshot(params string[] devices)
	{
		return "{\"type\":\"snapshot\",\"version\":1,\"trayMode\":\"PerDevice\",\"devices\":["
			+ string.Join(",", devices) + "]}";
	}
}
