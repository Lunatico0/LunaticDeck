using MacroDeckHost.Integrations.LunaticSonar.Protocol;

namespace MacroDeckHost.Tests.UnitTests.LunaticSonar;

public class SonarBackoffTests
{
	[TestCase(0, 2)]
	[TestCase(1, 2)]
	[TestCase(2, 4)]
	[TestCase(3, 8)]
	[TestCase(4, 16)]
	[TestCase(5, 32)]
	[TestCase(6, 60)]
	[TestCase(7, 60)]
	[TestCase(1000, 60)]
	[TestCase(int.MaxValue, 60)]
	public void Backoff_doubles_from_two_seconds_up_to_a_minute(int failures, int expectedSeconds)
	{
		Assert.That(SonarBackoff.Delay(failures), Is.EqualTo(TimeSpan.FromSeconds(expectedSeconds)));
	}
}
