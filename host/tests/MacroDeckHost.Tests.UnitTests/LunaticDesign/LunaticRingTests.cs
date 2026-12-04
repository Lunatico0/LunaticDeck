using MacroDeckHost.LunaticDesign;

namespace MacroDeckHost.Tests.UnitTests.LunaticDesign;

[TestFixture]
internal sealed class LunaticRingTests
{
	[TestCase(0, 0)]
	[TestCase(1, 1)]
	[TestCase(12, 1)]
	[TestCase(13, 2)]
	[TestCase(46, 4)]
	[TestCase(82, 7)]
	[TestCase(100, 8)]
	[TestCase(150, 8)]
	[TestCase(-5, 0)]
	public void LitSegments_IsTheCeilingOfPercentTimesEightOverAHundred(int percent, int lit)
	{
		Assert.That(LunaticRing.LitSegments(percent), Is.EqualTo(lit));
	}

	[TestCase(100, false, LunaticRingLevel.High)]
	[TestCase(51, false, LunaticRingLevel.High)]
	[TestCase(50, false, LunaticRingLevel.Medium)]
	[TestCase(21, false, LunaticRingLevel.Medium)]
	[TestCase(20, false, LunaticRingLevel.Low)]
	[TestCase(0, false, LunaticRingLevel.Low)]
	[TestCase(10, true, LunaticRingLevel.Charging)]
	[TestCase(90, true, LunaticRingLevel.Charging)]
	public void LevelOf_FollowsTheBatteryRules(int percent, bool charging, LunaticRingLevel level)
	{
		Assert.That(LunaticRing.LevelOf(percent, charging), Is.EqualTo(level));
	}

	[Test]
	public void LevelOf_UsesTheDeviceOwnLowThreshold_AndNoPercentIsUnknown()
	{
		Assert.Multiple(() =>
		{
			Assert.That(LunaticRing.LevelOf(30, false, 35), Is.EqualTo(LunaticRingLevel.Low));
			Assert.That(LunaticRing.LevelOf(null, false), Is.EqualTo(LunaticRingLevel.Unknown));
		});
	}

	[TestCase(LunaticRingLevel.High, LunaticPalette.Success)]
	[TestCase(LunaticRingLevel.Medium, LunaticPalette.Warning)]
	[TestCase(LunaticRingLevel.Low, LunaticPalette.Danger)]
	[TestCase(LunaticRingLevel.Charging, LunaticPalette.Info)]
	[TestCase(LunaticRingLevel.Unknown, LunaticPalette.InkMuted)]
	public void ColorOf_FollowsTheSpec(LunaticRingLevel level, string color)
	{
		Assert.That(LunaticRing.ColorOf(level), Is.EqualTo(color));
	}

	[Test]
	public void SegmentPath_IsAClosedBandPerSegment()
	{
		Assert.Multiple(() =>
		{
			Assert.That(LunaticRing.Segments, Is.EqualTo(8));
			Assert.That(LunaticRing.SegmentPath(0), Does.StartWith("M").And.EndWith("Z"));
			Assert.Throws<ArgumentOutOfRangeException>(() => LunaticRing.SegmentPath(8));
		});
	}
}
