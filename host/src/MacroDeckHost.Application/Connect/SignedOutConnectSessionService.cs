namespace MacroDeckHost.Application.Connect;

public sealed class SignedOutConnectSessionService : IConnectSessionService
{
	public ConnectSessionSnapshot Current => ConnectSessionSnapshot.SignedOut;

	public event EventHandler<ConnectSessionSnapshot>? SessionChanged
	{
		add { }
		remove { }
	}

	public Task<string> GetAccessToken(CancellationToken cancellationToken = default)
	{
		throw new ConnectAuthRejectedException("LunaticDeck has no accounts.");
	}
}
