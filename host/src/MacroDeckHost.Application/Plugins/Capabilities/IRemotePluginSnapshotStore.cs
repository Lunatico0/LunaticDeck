namespace MacroDeckHost.Application.Plugins.Capabilities;

public interface IRemotePluginSnapshotStore
{
	RemotePluginCapabilitySnapshot GetSnapshot(string pluginId);

	bool Has(string pluginId);

	/// <summary>The snapshot of one integration of a plugin. The plugin's implicit integration (id equal to the
	/// plugin id) is the one the single-argument members address.</summary>
	RemotePluginCapabilitySnapshot GetSnapshot(string pluginId, string integrationId)
	{
		return integrationId == pluginId
			? GetSnapshot(pluginId)
			: RemotePluginCapabilitySnapshot.Empty(pluginId) with { IntegrationId = integrationId };
	}

	bool Has(string pluginId, string integrationId)
	{
		return integrationId == pluginId && Has(pluginId);
	}

	Task SaveAsync(RemotePluginCapabilitySnapshot snapshot, CancellationToken cancellationToken = default);

	Task RemoveAsync(string pluginId, CancellationToken cancellationToken = default);
}
