namespace MacroDeckHost.Integrations.LunaticBattery.Models;

// The kinds Lunatic Battery reports; anything else reads as Other.
internal enum DeviceKind
{
	Mouse,
	Keyboard,
	Headset,
	Gamepad,
	Other
}

internal enum DeviceCharge
{
	Unknown,
	Discharging,
	Charging,
	Full
}

// The level Lunatic Battery already worked out from the percent and the low threshold.
internal enum DeviceLevel
{
	High,
	Medium,
	Low,
	Charging,
	Unknown
}

// One device as the pipe sends it. Percent is null when Lunatic Battery has no reading. LitSegments (0 to 8)
// is how many ring segments to light, as Lunatic Battery computed it. LastReadAt is when it last read the
// device (UTC), or null when it never has or the line did not say; only the battery list uses it.
internal sealed record LunaticBatteryDevice(
	string Id,
	string DisplayName,
	DeviceKind Kind,
	int? Percent,
	DeviceCharge Charge,
	DeviceLevel Level,
	int LitSegments,
	int? LowThreshold,
	bool Pinned,
	bool Hidden,
	DateTimeOffset? LastReadAt = null);
