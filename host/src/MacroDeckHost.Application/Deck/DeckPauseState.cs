namespace MacroDeckHost.Application.Deck;

public sealed class DeckPauseState : IDeckPauseState
{
	private volatile bool _paused;

	public bool IsPaused => _paused;

	public void SetPaused(bool paused)
	{
		_paused = paused;
	}
}
