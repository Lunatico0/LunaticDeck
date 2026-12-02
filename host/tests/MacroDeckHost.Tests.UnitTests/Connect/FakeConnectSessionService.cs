using MacroDeckHost.Application.Connect;

namespace MacroDeckHost.Tests.UnitTests.Connect;

internal sealed class FakeConnectSessionService : IConnectSessionService
{
	public ConnectSessionSnapshot Current { get; set; } = ConnectSessionSnapshot.SignedOut;

	public event EventHandler<ConnectSessionSnapshot>? SessionChanged;

	public Task<string> GetAccessToken(CancellationToken cancellationToken = default)
	{
		return Task.FromResult("access-token");
	}

	public void Publish(ConnectSessionSnapshot snapshot)
	{
		Current = snapshot;
		SessionChanged?.Invoke(this, snapshot);
	}

	public static ConnectSessionSnapshot SignedIn(string? pictureUrl, string subject = "sub-1")
	{
		return new ConnectSessionSnapshot(ConnectAccountStatus.SignedIn,
			ConnectConnectivity.Ok,
			new ConnectAccount(subject, "Ada Lovelace", pictureUrl, null, []),
			null,
			null,
			null);
	}
}
