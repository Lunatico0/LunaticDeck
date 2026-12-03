using MacroDeckHost.Integrations.LunaticBattery.Models;

namespace MacroDeckHost.Integrations.LunaticBattery.Variables;

// What the variables show. Devices: every visible device seen so far, with the last reading it had; the ones in
// the last snapshot first, in its order. A device that leaves the snapshot (a mouse turned off), or every device
// while the pipe is not there, keeps its last value. Only a device the user hides is forgotten. Lowest: the
// lowest percent among the devices in the last open snapshot, never one that left.
internal sealed record BatteryReadings(IReadOnlyList<LunaticBatteryDevice> Devices, int? Lowest)
{
	public static readonly BatteryReadings Empty = new([], null);

	public BatteryReadings Next(BatterySnapshot snapshot)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		if (!snapshot.IsOpen)
		{
			return this;
		}

		var inSnapshot = snapshot.Devices.Select(device => device.Id).ToHashSet(StringComparer.Ordinal);
		var present = snapshot.Devices.Where(device => !device.Hidden);
		var gone = Devices.Where(device => !inSnapshot.Contains(device.Id));
		return new BatteryReadings([.. present.Concat(gone).Take(BatteryVariables.MaxDevices)],
			BatteryVariables.Lowest(snapshot));
	}

	public bool Equals(BatteryReadings? other)
	{
		return other is not null && Lowest == other.Lowest && Devices.SequenceEqual(other.Devices);
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(Lowest, Devices.Count);
	}
}
