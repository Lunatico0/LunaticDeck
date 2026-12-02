namespace MacroDeckHost.Application.Connect;

/// <summary>
/// Minimal seam left for the Store, which is removed in the next step. LunaticDeck has no accounts,
/// so the only implementation is <see cref="SignedOutConnectSessionService"/>.
/// </summary>
public interface IConnectSessionService
{
	ConnectSessionSnapshot Current { get; }

	event EventHandler<ConnectSessionSnapshot>? SessionChanged;

	/// <summary>Always throws <see cref="ConnectAuthRejectedException"/>: there is no account to ask.</summary>
	Task<string> GetAccessToken(CancellationToken cancellationToken = default);
}
