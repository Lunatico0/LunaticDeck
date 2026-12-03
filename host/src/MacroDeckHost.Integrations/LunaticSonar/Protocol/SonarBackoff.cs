namespace MacroDeckHost.Integrations.LunaticSonar.Protocol;

// How long to wait before looking for Sonar again: 2, 4, 8, 16 and 32 seconds, then once a minute.
internal static class SonarBackoff
{
	public static readonly TimeSpan Max = TimeSpan.FromSeconds(60);

	private static readonly TimeSpan First = TimeSpan.FromSeconds(2);

	public static TimeSpan Delay(int consecutiveFailures)
	{
		var exponent = Math.Clamp(consecutiveFailures - 1, 0, 6);
		var delay = First * (1 << exponent);
		return delay < Max ? delay : Max;
	}
}
