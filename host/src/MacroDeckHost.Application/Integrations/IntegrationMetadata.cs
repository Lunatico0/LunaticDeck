using MacroDeck.Sdk;

namespace MacroDeckHost.Application.Integrations;

public sealed record IntegrationMetadata
{
	public static readonly IntegrationMetadata Default = new();

	public MacroDeckPlatform Platforms { get; init; } = MacroDeckPlatform.All;

	public bool EnabledByDefault { get; init; } = true;

	/// <summary>The plugin that owns an integration of origin Plugin. Only that plugin may replace it. When left
	/// out, the integration's own id stands in, which is what a remote plugin adapter has always been.</summary>
	public string? OwnerPluginId { get; init; }
}
