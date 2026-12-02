using System.Text.Json;
using MacroDeck.Plugin.Protocol.Envelope;
using MacroDeck.Plugin.Protocol.Errors;

namespace MacroDeckHost.Application.Plugins.Capabilities;

/// <summary>
/// An invoker with a fixed owner. An integration adapter invokes through it without knowing which plugin
/// or integration it belongs to: the wrapper names both on every request.
/// </summary>
public sealed class IntegrationScopedInvoker : IPluginCapabilityInvoker
{
	private readonly IPluginCapabilityInvoker _inner;
	private readonly string _pluginId;
	private readonly string _integrationId;

	public IntegrationScopedInvoker(IPluginCapabilityInvoker inner, string pluginId, string integrationId)
	{
		ArgumentNullException.ThrowIfNull(inner);
		ArgumentException.ThrowIfNullOrEmpty(pluginId);
		ArgumentException.ThrowIfNullOrEmpty(integrationId);

		_inner = inner;
		_pluginId = pluginId;
		_integrationId = integrationId;
	}

	public Task<JsonElement?> InvokeAsync(
		string pluginId,
		CapabilityInvokeRequest request,
		CancellationToken cancellationToken)
	{
		return _inner.InvokeAsync(_pluginId, request with { IntegrationId = _integrationId }, cancellationToken);
	}

	public bool TryComplete(string pluginId, ProtocolEnvelope result)
	{
		return _inner.TryComplete(pluginId, result);
	}

	public void AbortAll(string pluginId, ProtocolError reason)
	{
		_inner.AbortAll(pluginId, reason);
	}

	public bool IsLiveActionExecute(string pluginId, string correlationId)
	{
		return _inner.IsLiveActionExecute(pluginId, correlationId);
	}
}
