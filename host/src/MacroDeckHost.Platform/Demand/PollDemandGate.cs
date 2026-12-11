namespace MacroDeckHost.Platform.Demand;

/// <summary>Tells a music poll whether anyone is looking at its result. Open until told otherwise, so
/// a host that never wires it keeps polling as before. While it is closed the poll loop parks without a
/// timer, and opening it wakes the loop for an immediate read.</summary>
public sealed class PollDemandGate
{
	private int _open = 1;

	public bool IsOpen => Volatile.Read(ref _open) == 1;

	/// <summary>Raised after the gate went from closed to open.</summary>
	public event Action? Opened;

	public void Set(bool open)
	{
		if (Interlocked.Exchange(ref _open, open ? 1 : 0) == (open ? 1 : 0))
		{
			return;
		}

		if (open)
		{
			Opened?.Invoke();
		}
	}
}
