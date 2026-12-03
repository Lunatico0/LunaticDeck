namespace MacroDeckHost.Application.Ui.Transport.Messages.Localization;

public class GetLocalizationRequest
{
	// Optional and per request only: a client that is not in the host's language (the phone) asks for the
	// catalogue in its own. Nothing is stored; absent or unsupported means the host's culture.
	public string? Culture { get; init; }
}
