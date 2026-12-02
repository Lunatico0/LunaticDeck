namespace MacroDeck.Plugin.Protocol.Handshake;

/// <summary>
/// One integration a plugin hosts, declared in <see cref="PluginSessionRequest.Integrations" />. The id
/// must be the plugin id or sit under it (<c>com.example.app.audio</c> for plugin <c>com.example.app</c>);
/// the host decides and answers with an <see cref="IntegrationNegotiationResult" />.
/// </summary>
public sealed record DeclaredIntegration
{
	public required string Id { get; init; }

	public string? DisplayName { get; init; }
}
