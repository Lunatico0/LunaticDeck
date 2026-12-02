using MacroDeckHost.Application.Plugins.Assets;
using MacroDeck.Localization;

namespace MacroDeckHost.Application.Plugins.Capabilities.Adapters;

public static class RemotePluginIntegrationFactory
{
	public static RemotePluginIntegration Create(
		string pluginId,
		LocalizedText displayName,
		string version,
		RemotePluginCapabilitySnapshot snapshot,
		IPluginCapabilityInvoker hostInvoker,
		IRemotePluginConnectionState connectionState,
		IPluginAssetCache assetCache,
		bool hasIcon,
		bool hasConfigFlow,
		bool hasDynamicEventOptions,
		string? integrationId = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(pluginId);
		ArgumentException.ThrowIfNullOrEmpty(version);
		ArgumentNullException.ThrowIfNull(snapshot);
		ArgumentNullException.ThrowIfNull(hostInvoker);
		ArgumentNullException.ThrowIfNull(connectionState);
		ArgumentNullException.ThrowIfNull(assetCache);

		integrationId = string.IsNullOrEmpty(integrationId) ? pluginId : integrationId;

		// A plugin's implicit integration must be named. A distinct one may leave the name out: its id stands in.
		if (displayName.IsEmpty && integrationId == pluginId)
		{
			throw new ArgumentException("A display name is required.", nameof(displayName));
		}

		if (displayName.IsEmpty)
		{
			displayName = LocalizedText.FromLiteral(integrationId);
		}

		// The adapter invokes through a wrapper that fixes its owner: the plugin answers, the integration is named.
		// For the plugin's implicit integration the integration id is the plugin id, so the wire bytes do not change.
		IPluginCapabilityInvoker invoker = new IntegrationScopedInvoker(hostInvoker, pluginId, integrationId);

		return (hasIcon, hasConfigFlow, hasDynamicEventOptions) switch
		{
			(false, false, false) => new RemotePluginIntegrationPlain(pluginId,
				integrationId,
				displayName,
				version,
				snapshot,
				invoker,
				connectionState,
				assetCache),
			(true, false, false) => new RemotePluginIntegrationWithIcon(pluginId,
				integrationId,
				displayName,
				version,
				snapshot,
				invoker,
				connectionState,
				assetCache),
			(false, true, false) => new RemotePluginIntegrationWithConfigFlow(pluginId,
				integrationId,
				displayName,
				version,
				snapshot,
				invoker,
				connectionState,
				assetCache),
			(false, false, true) => new RemotePluginIntegrationWithDynamicEventOptions(pluginId,
				integrationId,
				displayName,
				version,
				snapshot,
				invoker,
				connectionState,
				assetCache),
			(true, true, false) => new RemotePluginIntegrationWithIconAndConfigFlow(pluginId,
				integrationId,
				displayName,
				version,
				snapshot,
				invoker,
				connectionState,
				assetCache),
			(true, false, true) => new RemotePluginIntegrationWithIconAndDynamicEventOptions(pluginId,
				integrationId,
				displayName,
				version,
				snapshot,
				invoker,
				connectionState,
				assetCache),
			(false, true, true) => new RemotePluginIntegrationWithConfigFlowAndDynamicEventOptions(pluginId,
				integrationId,
				displayName,
				version,
				snapshot,
				invoker,
				connectionState,
				assetCache),
			(true, true, true) => new RemotePluginIntegrationWithIconConfigFlowAndDynamicEventOptions(pluginId,
				integrationId,
				displayName,
				version,
				snapshot,
				invoker,
				connectionState,
				assetCache)
		};
	}
}
