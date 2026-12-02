namespace MacroDeck.Plugin.Protocol.Handshake;

/// <summary>
/// The host's answer to one <see cref="DeclaredIntegration" />. Rejection is never fatal to the session:
/// the plugin keeps running without that integration, the same way a rejected capability degrades a
/// session instead of ending it.
/// </summary>
public sealed record IntegrationNegotiationResult
{
	public required string Id { get; init; }

	public required bool Accepted { get; init; }

	/// <summary>One of <see cref="IntegrationNegotiationReasons" />.</summary>
	public required string Reason { get; init; }

	public static IntegrationNegotiationResult Accept(string id)
	{
		return new IntegrationNegotiationResult
			{ Id = id, Accepted = true, Reason = IntegrationNegotiationReasons.Accepted };
	}

	public static IntegrationNegotiationResult Reject(string id, string reason)
	{
		if (string.Equals(reason, IntegrationNegotiationReasons.Accepted, StringComparison.Ordinal))
		{
			throw new ArgumentException("A rejection needs a rejection reason, not 'accepted'.", nameof(reason));
		}

		return new IntegrationNegotiationResult { Id = id, Accepted = false, Reason = reason };
	}
}
