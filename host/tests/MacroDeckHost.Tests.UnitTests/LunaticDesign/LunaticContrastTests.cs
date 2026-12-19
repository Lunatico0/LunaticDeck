using MacroDeckHost.LunaticDesign;

namespace MacroDeckHost.Tests.UnitTests.LunaticDesign;

[TestFixture]
public class LunaticContrastTests
{
	[TestCase("#ffffff", "#0f766e", 5.47)]
	[TestCase("#ffffff", "#14b8a6", 2.49)]
	[TestCase("#03201c", "#14b8a6", 6.87)]
	[TestCase("#000000", "#ffffff", 21.0)]
	[TestCase("#ffffff", "#ffffff", 1.0)]
	public void Ratio_IsTheWcagRatio_InEitherOrder(string foreground, string background, double expected)
	{
		Assert.Multiple(() =>
		{
			Assert.That(LunaticContrast.Ratio(foreground, background), Is.EqualTo(expected).Within(0.01));
			Assert.That(LunaticContrast.Ratio(background, foreground), Is.EqualTo(expected).Within(0.01));
		});
	}

	[TestCase("#ffffff", "#0f766e", true)]
	[TestCase("#ffffff", "#14b8a6", false)]
	[TestCase("#03201c", "#14b8a6", true)]
	public void IsReadable_NeedsTheAaRatioForNormalText(string foreground, string background, bool readable)
	{
		Assert.That(LunaticContrast.IsReadable(foreground, background), Is.EqualTo(readable));
	}

	[TestCase(null, "#ffffff")]
	[TestCase("#ffffff", "nonsense")]
	[TestCase("", "#ffffff")]
	[TestCase("#fff", "#000000")]
	public void ARatioNeedsTwoValidColors_AndAnythingElseIsNull(string? foreground, string? background)
	{
		Assert.Multiple(() =>
		{
			Assert.That(LunaticContrast.Ratio(foreground, background), Is.Null);
			Assert.That(LunaticContrast.IsReadable(foreground, background), Is.True, "nothing to warn about");
		});
	}
}
