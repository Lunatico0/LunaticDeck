namespace MacroDeckHost.Application.Deck;

// Tray "pause deck" switch. In memory only: it starts unpaused and a host restart clears it.
public interface IDeckPauseState
{
	bool IsPaused { get; }

	void SetPaused(bool paused);
}
