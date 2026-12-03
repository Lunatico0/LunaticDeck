namespace MacroDeckHost.Integrations.LunaticBattery.Models;

// The whole device list Lunatic Battery sent last, hidden devices included. IsOpen is false while the pipe is
// not there; then the list is empty.
internal sealed record BatterySnapshot(bool IsOpen, IReadOnlyList<LunaticBatteryDevice> Devices)
{
	public static readonly BatterySnapshot NotOpen = new(false, []);

	public bool Equals(BatterySnapshot? other)
	{
		return other is not null && IsOpen == other.IsOpen && Devices.SequenceEqual(other.Devices);
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(IsOpen, Devices.Count);
	}
}
