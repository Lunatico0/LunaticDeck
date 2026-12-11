using MacroDeckHost.Integrations.LunaticBattery.Models;

namespace MacroDeckHost.Integrations.LunaticBattery.Widgets;

// What the widget reads: the last snapshot, plus the event raised when it changes.
internal interface IBatteryWidgetSource
{
	event EventHandler? Changed;

	BatterySnapshot Current { get; }
}

// The snapshot as the widget draws it: visible devices only, pinned first, then in the order Lunatic Battery
// sent them. Small and Large are the fits for 4 and 6 places, worked out once per snapshot.
// Primary is the one device of the 1x1.
internal sealed record BatteryWidgetState
{
	public const int SmallCapacity = 4;
	public const int LargeCapacity = 6;

	public bool IsOpen { get; init; }

	public IReadOnlyList<LunaticBatteryDevice> Devices { get; init; } = [];

	public BatteryFit Small { get; init; } = new([], 0);

	public BatteryFit Large { get; init; } = new([], 0);

	// The only device the 1x1 draws (BatteryWidgetLayout.Primary).
	public LunaticBatteryDevice? Primary { get; init; }

	public BatteryFit FitFor(int capacity)
	{
		return capacity >= LargeCapacity ? Large : Small;
	}

	public bool Equals(BatteryWidgetState? other)
	{
		return other is not null && IsOpen == other.IsOpen && Devices.SequenceEqual(other.Devices);
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(IsOpen, Devices.Count);
	}
}

internal static class BatteryWidgetStateResolver
{
	public static BatteryWidgetState Resolve(BatterySnapshot snapshot)
	{
		return Resolve(snapshot, BatteryWidgetFilter.None);
	}

	// The widget's own choice applies to the visible devices: the chosen ids (empty means all; one that is not
	// in the snapshot is skipped), then at most Max of them, always in the display order.
	public static BatteryWidgetState Resolve(BatterySnapshot snapshot, BatteryWidgetFilter filter)
	{
		ArgumentNullException.ThrowIfNull(snapshot);
		ArgumentNullException.ThrowIfNull(filter);

		if (!snapshot.IsOpen)
		{
			return new BatteryWidgetState();
		}

		// The reading time only matters to the battery list; leaving it out keeps a new reading from redrawing the widget.
		var visible = snapshot.Devices.Where(device => !device.Hidden).Select(device => device with { LastReadAt = null }).ToList();
		IEnumerable<LunaticBatteryDevice> ordered = [.. visible.Where(device => device.Pinned), .. visible.Where(device => !device.Pinned)];
		if (filter.DeviceIds.Count > 0)
		{
			var chosen = filter.DeviceIds.ToHashSet(StringComparer.Ordinal);
			ordered = ordered.Where(device => chosen.Contains(device.Id));
		}

		if (filter.Max is { } max)
		{
			ordered = ordered.Take(max);
		}

		IReadOnlyList<LunaticBatteryDevice> devices = [.. ordered];

		return new BatteryWidgetState
		{
			IsOpen = true,
			Devices = devices,
			Primary = BatteryWidgetLayout.Primary(devices),
			Small = BatteryWidgetLayout.Fit(devices, BatteryWidgetState.SmallCapacity),
			Large = BatteryWidgetLayout.Fit(devices, BatteryWidgetState.LargeCapacity)
		};
	}

	// What the preview shows when Lunatic Battery is not around: one device per level.
	public static BatteryWidgetState Sample()
	{
		return Resolve(new BatterySnapshot(true,
		[
			new LunaticBatteryDevice("sample-mouse", "Mouse", DeviceKind.Mouse, 82, DeviceCharge.Discharging,
				DeviceLevel.High, 7, 20, false, false),
			new LunaticBatteryDevice("sample-keyboard", "Keyboard", DeviceKind.Keyboard, 41, DeviceCharge.Discharging,
				DeviceLevel.Medium, 4, 20, false, false),
			new LunaticBatteryDevice("sample-headset", "Headset", DeviceKind.Headset, 12, DeviceCharge.Discharging,
				DeviceLevel.Low, 1, 20, false, false),
			new LunaticBatteryDevice("sample-gamepad", "Gamepad", DeviceKind.Gamepad, 64, DeviceCharge.Charging,
				DeviceLevel.Charging, 6, 20, false, false)
		]));
	}
}
