namespace MacroDeckHost.Integrations.LunaticBattery.Protocol;

// How long to wait before opening the pipe again: 5, 10, 20 and 40 seconds, then once a minute.
internal static class BatteryBackoff
{
	public static readonly TimeSpan Max = TimeSpan.FromSeconds(60);

	private static readonly TimeSpan First = TimeSpan.FromSeconds(5);

	public static TimeSpan Delay(int consecutiveFailures)
	{
		var exponent = Math.Clamp(consecutiveFailures - 1, 0, 4);
		var delay = First * (1 << exponent);
		return delay < Max ? delay : Max;
	}
}
