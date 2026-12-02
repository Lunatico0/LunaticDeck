using MacroDeckHost.Application.Plugins.Trust;

namespace MacroDeckHost.Infrastructure.Plugins.Trust;

/// <summary>
/// LunaticDeck has no registry to publish revocations, so the list is always empty.
/// </summary>
public sealed class NoPluginRevocationSource : IPluginRevocationSource
{
	public Task<PluginRevocationResult> CheckAsync(
		string certificateId,
		string? issuerCertificateId,
		CancellationToken cancellationToken = default)
	{
		return Task.FromResult(new PluginRevocationResult(PluginRevocationStatus.NotRevoked, null));
	}
}
