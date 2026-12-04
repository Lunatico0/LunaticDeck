namespace MacroDeckHost.Application.Ui.Sessions;

/// <summary>
/// Host-internal: an in-process session that needs the registry id it is served under. The public
/// <c>UiSessionRequest</c> carries no session id, so <c>InProcessUiSessionProvider</c> hands it over right after
/// the provider created the session and before the session starts publishing. Never part of the SDK.
/// </summary>
public interface IHostUiSessionBound
{
	void BindHostUiSession(string sessionId);
}
