using MacroDeckHost.Integrations.LunaticBattery.Models;

namespace MacroDeckHost.Integrations.LunaticBattery.Widgets;

// The devices a layout with room for `capacity` rings draws, and how many it leaves out ("+N").
internal sealed record BatteryFit(IReadOnlyList<LunaticBatteryDevice> Shown, int More)
{
	public bool Equals(BatteryFit? other)
	{
		return other is not null && More == other.More && Shown.SequenceEqual(other.Shown);
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(More, Shown.Count);
	}
}

internal static class BatteryWidgetLayout
{
	// When everything fits, every device is drawn in display order. When not, one place goes to "+N" and the
	// rest keep the devices to watch: pinned first, then the lowest percent (no reading last), then display
	// order to break ties. The kept devices are still drawn in display order.
	public static BatteryFit Fit(IReadOnlyList<LunaticBatteryDevice> devices, int capacity)
	{
		ArgumentNullException.ThrowIfNull(devices);
		ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 2);

		if (devices.Count <= capacity)
		{
			return new BatteryFit(devices, 0);
		}

		var keep = devices
			.Select((device, index) => (device, index))
			.OrderBy(pair => pair.device.Pinned ? 0 : 1)
			.ThenBy(pair => pair.device.Percent is null ? 1 : 0)
			.ThenBy(pair => pair.device.Percent ?? 0)
			.ThenBy(pair => pair.index)
			.Take(capacity - 1)
			.OrderBy(pair => pair.index)
			.Select(pair => pair.device)
			.ToList();

		return new BatteryFit(keep, devices.Count - keep.Count);
	}

	// The devices from the lowest charge to the highest, no reading last; display order breaks ties.
	public static IReadOnlyList<LunaticBatteryDevice> ByLowest(IReadOnlyList<LunaticBatteryDevice> devices)
	{
		ArgumentNullException.ThrowIfNull(devices);

		return
		[
			.. devices
				.Select((device, index) => (device, index))
				.OrderBy(pair => pair.device.Percent is null ? 1 : 0)
				.ThenBy(pair => pair.device.Percent ?? 0)
				.ThenBy(pair => pair.index)
				.Select(pair => pair.device)
		];
	}

	// The one device a 1x1 draws: the first pinned one, or else the lowest percent. Charging devices come after
	// the ones that are not, and devices with no reading last; display order breaks ties.
	public static LunaticBatteryDevice? Primary(IReadOnlyList<LunaticBatteryDevice> devices)
	{
		ArgumentNullException.ThrowIfNull(devices);

		return devices
			.Select((device, index) => (device, index))
			.OrderBy(pair => pair.device.Pinned ? 0 : 1)
			.ThenBy(pair => pair.device.Percent is null ? 2 : IsCharging(pair.device) ? 1 : 0)
			.ThenBy(pair => pair.device.Percent ?? 0)
			.ThenBy(pair => pair.index)
			.Select(pair => pair.device)
			.FirstOrDefault();
	}

	private static bool IsCharging(LunaticBatteryDevice device)
	{
		return device.Level == DeviceLevel.Charging || device.Charge == DeviceCharge.Charging;
	}
}
