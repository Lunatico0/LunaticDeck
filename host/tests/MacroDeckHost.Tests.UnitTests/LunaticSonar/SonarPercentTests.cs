using MacroDeckHost.Integrations.LunaticSonar.Models;

namespace MacroDeckHost.Tests.UnitTests.LunaticSonar;

public class SonarPercentTests
{
	[TestCase(0.7, 70)]
	[TestCase(0.125, 13)]
	[TestCase(0.124, 12)]
	[TestCase(0, 0)]
	[TestCase(1, 100)]
	[TestCase(-0.2, 0)]
	[TestCase(1.5, 100)]
	[TestCase(double.NaN, 0)]
	public void Level_to_percent_rounds_and_clamps(double level, int expected)
	{
		Assert.That(SonarPercent.ToPercent(level), Is.EqualTo(expected));
	}

	[TestCase(70, 0.7)]
	[TestCase(0, 0.0)]
	[TestCase(100, 1.0)]
	[TestCase(150, 1.0)]
	[TestCase(-5, 0.0)]
	public void Percent_to_level_clamps(int percent, double expected)
	{
		Assert.That(SonarPercent.ToLevel(percent), Is.EqualTo(expected).Within(1e-9));
	}

	private static readonly object[] Readable =
	[
		new object[] { 42, 42 },
		new object[] { 42.6, 43 },
		new object[] { 42.4f, 42 },
		new object[] { 7L, 7 },
		new object[] { 55.5m, 56 },
		new object[] { "33", 33 },
		new object[] { "12.5", 13 },
		new object[] { 150, 100 },
		new object[] { -3, 0 }
	];

	[TestCaseSource(nameof(Readable))]
	public void Written_values_are_read_rounded_and_clamped(object value, int expected)
	{
		Assert.That(SonarPercent.TryRead(value, out var percent), Is.True);
		Assert.That(percent, Is.EqualTo(expected));
	}

	private static readonly object?[] Unreadable = [null, "abc", double.NaN, double.PositiveInfinity, true];

	[TestCaseSource(nameof(Unreadable))]
	public void Written_values_that_are_not_numbers_are_rejected(object? value)
	{
		Assert.That(SonarPercent.TryRead(value, out _), Is.False);
	}
}
