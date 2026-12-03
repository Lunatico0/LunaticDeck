using MacroDeck.Sdk.Actions;

namespace MacroDeck.Sdk.Tests.UnitTests.Actions;

[TestFixture]
public class ActionStateToneTests
{
	[Test]
	public void An_appearance_without_a_tone_is_neutral()
	{
		Assert.That(new ActionStateAppearance { BackgroundColor = "#2f855a" }.Tone, Is.Null);
	}

	[Test]
	public void An_appearance_keeps_the_tone_it_was_given()
	{
		var appearance = new ActionStateAppearance { Tone = ActionStateTones.Danger };

		Assert.That(appearance.Tone, Is.EqualTo("danger"));
	}

	[Test]
	public void The_tone_names_are_the_wire_names()
	{
		Assert.Multiple(() =>
		{
			Assert.That(ActionStateTones.Neutral, Is.EqualTo("neutral"));
			Assert.That(ActionStateTones.Active, Is.EqualTo("active"));
			Assert.That(ActionStateTones.Danger, Is.EqualTo("danger"));
		});
	}
}
