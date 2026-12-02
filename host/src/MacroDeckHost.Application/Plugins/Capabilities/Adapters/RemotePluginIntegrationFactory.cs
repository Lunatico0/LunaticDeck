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
		bool hasDynamicEventOptions)
	{
		ArgumentException.ThrowIfNullOrEmpty(pluginId);
		ArgumentException.ThrowIfNullOrEmpty(version);
		ArgumentNullException.ThrowIfNull(snapshot);
		ArgumentNullException.ThrowIfNull(hostInvoker);
		ArgumentNullException.ThrowIfNull(connectionState);
		ArgumentNullException.ThrowIfNull(assetCache);

		if (displayName.IsEmpty)
		{
			throw new ArgumentException("A display name is required.", nameof(displayName));
		}

		// The adapter invokes through a wrapper that fixes its owner. Today the integration is the plugin's
		// implicit one, so the integration id is the plugin id and the wire bytes do not change.
		IPluginCapabilityInvoker invoker = new IntegrationScopedInvoker(hostInvoker, pluginId, pluginId);

		return (hasIcon, hasConfigFlow, hasDynamicEventOptions) switch
		{
			(false, false, false) => new RemotePluginIntegrationPlain(pluginId,
				displayName,
				version,
				snapshot,
				invoker,
				connectionState,
				assetCache),
			(true, false, false) => new RemotePluginIntegrationWithIcon(pluginId,
				displayName,
				version,
				snapshot,
				invoker,
				connectionState,
				assetCache),
			(false, true, false) => new RemotePluginIntegrationWithConfigFlow(pluginId,
				displayName,
				version,
				snapshot,
				invoker,
				connectionState,
				assetCache),
			(false, false, true) => new RemotePluginIntegrationWithDynamicEventOptions(pluginId,
				displayName,
				version,
				snapshot,
				invoker,
				connectionState,
				assetCache),
			(true, true, false) => new RemotePluginIntegrationWithIconAndConfigFlow(pluginId,
				displayName,
				version,
				snapshot,
				invoker,
				connectionState,
				assetCache),
			(true, false, true) => new RemotePluginIntegrationWithIconAndDynamicEventOptions(pluginId,
				displayName,
				version,
				snapshot,
				invoker,
				connectionState,
				assetCache),
			(false, true, true) => new RemotePluginIntegrationWithConfigFlowAndDynamicEventOptions(pluginId,
				displayName,
				version,
				snapshot,
				invoker,
				connectionState,
				assetCache),
			(true, true, true) => new RemotePluginIntegrationWithIconConfigFlowAndDynamicEventOptions(pluginId,
				displayName,
				version,
				snapshot,
				invoker,
				connectionState,
				assetCache)
		};
	}
}
