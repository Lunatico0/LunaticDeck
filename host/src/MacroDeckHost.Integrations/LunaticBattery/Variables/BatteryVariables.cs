using System.Security.Cryptography;
using System.Text;
using MacroDeck.Sdk.Variables;
using MacroDeckHost.Integrations.LunaticBattery.Models;
using Strings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticBattery.Variables;

namespace MacroDeckHost.Integrations.LunaticBattery.Variables;

// lunatic_battery_<id>_percent for each known device (see BatteryReadings), plus lunatic_battery_lowest.
//
// The <id> segment comes from the pipe id: lowercase, every run of characters outside a-z and 0-9 becomes one
// "_", and leading or trailing "_" go. With nothing left it is "device_" plus 8 hex characters of the id's
// SHA-256. Longer than 40 characters, it keeps the first 31, then "_" and the same 8 hex characters, so the
// whole name fits the 64-character variable id. When two ids give the same segment, the id first in ordinal
// order keeps it and the others get the cut form with their hash.
internal static class BatteryVariables
{
	public const string Prefix = "lunatic_battery_";
	public const string Suffix = "_percent";
	public const string LowestName = Prefix + "lowest";

	// Same cap the battery catalog has per provider.
	public const int MaxDevices = 64;

	private const int MaxSegment = 40;
	private const int CutSegment = 31;
	private const int HashChars = 8;

	// Lunatic Battery pushes every change, so the host's own refresh is only a safety net.
	private static readonly TimeSpan HostRefreshInterval = TimeSpan.FromSeconds(30);

	public static string PercentName(string segment)
	{
		return Prefix + segment + Suffix;
	}

	public static string Segment(string id)
	{
		ArgumentNullException.ThrowIfNull(id);

		var builder = new StringBuilder(id.Length);
		foreach (var character in id.ToLowerInvariant())
		{
			if (character is >= 'a' and <= 'z' or >= '0' and <= '9')
			{
				builder.Append(character);
			}
			else if (builder.Length > 0 && builder[^1] != '_')
			{
				builder.Append('_');
			}
		}

		var segment = builder.ToString().TrimEnd('_');
		if (segment.Length == 0)
		{
			return "device_" + Hash(id);
		}

		return segment.Length > MaxSegment ? Hashed(segment, id) : segment;
	}

	// Each known device with its variable name, in readings order.
	public static IReadOnlyList<(LunaticBatteryDevice Device, string Name)> Names(BatteryReadings readings)
	{
		ArgumentNullException.ThrowIfNull(readings);

		var visible = readings.Devices.Take(MaxDevices).ToList();
		var segments = visible.Select(device => Segment(device.Id)).ToList();
		var owners = new Dictionary<string, string>(StringComparer.Ordinal);
		for (var index = 0; index < visible.Count; index++)
		{
			var id = visible[index].Id;
			if (!owners.TryGetValue(segments[index], out var owner) || string.CompareOrdinal(id, owner) < 0)
			{
				owners[segments[index]] = id;
			}
		}

		return
		[
			.. visible.Select((device, index) => (device, PercentName(owners[segments[index]] == device.Id
				? segments[index]
				: Hashed(segments[index], device.Id))))
		];
	}

	public static IReadOnlyList<VariableDefinition> Definitions(BatteryReadings readings)
	{
		return
		[
			.. Names(readings).Select(pair => VariableDefinition.Eager(pair.Name, VariableType.Numeric, 0, HostRefreshInterval) with
			{
				DisplayName = Strings.Percent(pair.Device.DisplayName),
				Description = Strings.PercentDescription(pair.Device.DisplayName)
			}),
			VariableDefinition.Eager(LowestName, VariableType.Numeric, 0, HostRefreshInterval) with
			{
				DisplayName = Strings.Lowest(),
				Description = Strings.LowestDescription()
			}
		];
	}

	public static VariableReading Read(BatteryReadings readings, string localId)
	{
		ArgumentNullException.ThrowIfNull(readings);

		if (localId == Id(LowestName))
		{
			return readings.Lowest is { } lowest ? VariableReading.Of(lowest) : VariableReading.Unavailable;
		}

		foreach (var (device, name) in Names(readings))
		{
			if (localId == Id(name))
			{
				return device.Percent is { } percent ? VariableReading.Of(percent) : VariableReading.Unavailable;
			}
		}

		return VariableReading.Unavailable;
	}

	// The lowest percent among visible devices that have one.
	public static int? Lowest(BatterySnapshot snapshot)
	{
		return snapshot.Devices.Where(device => !device.Hidden).Take(MaxDevices).Min(device => device.Percent);
	}

	// The ids, among those declared before or after, whose reading differs between two readings.
	public static IReadOnlyList<string> Changed(
		BatteryReadings before,
		BatteryReadings after,
		IEnumerable<VariableDefinition> declared)
	{
		return
		[
			.. declared
				.Select(definition => definition.ResolvedId)
				.OfType<string>()
				.Distinct(StringComparer.Ordinal)
				.Where(id => !Equals(Read(before, id).Value, Read(after, id).Value))
		];
	}

	public static string Id(string name)
	{
		return name.Replace('_', '-');
	}

	private static string Hashed(string segment, string id)
	{
		return segment[..Math.Min(segment.Length, CutSegment)].TrimEnd('_') + "_" + Hash(id);
	}

	private static string Hash(string id)
	{
		var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(id));
		return Convert.ToHexStringLower(bytes)[..HashChars];
	}
}
