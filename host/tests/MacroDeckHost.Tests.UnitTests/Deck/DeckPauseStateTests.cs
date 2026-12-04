using MacroDeckHost.Application.Deck;

namespace MacroDeckHost.Tests.UnitTests.Deck;

[TestFixture]
public class DeckPauseStateTests
{
	[Test]
	public void A_new_state_is_not_paused()
	{
		Assert.That(new DeckPauseState().IsPaused, Is.False);
	}

	[Test]
	public void Setting_paused_changes_the_state_both_ways()
	{
		var state = new DeckPauseState();

		state.SetPaused(true);
		var paused = state.IsPaused;
		state.SetPaused(false);

		Assert.Multiple(() =>
		{
			Assert.That(paused, Is.True);
			Assert.That(state.IsPaused, Is.False);
		});
	}
}
