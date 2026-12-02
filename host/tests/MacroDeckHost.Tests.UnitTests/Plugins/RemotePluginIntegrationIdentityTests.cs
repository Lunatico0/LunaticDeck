using System.Text.Json;
using MacroDeck.Localization;
using MacroDeck.Plugin.Protocol.Capabilities;
using MacroDeck.Plugin.Protocol.Capabilities.ConfigFlow;
using MacroDeck.Plugin.Protocol.Envelope;
using MacroDeck.Plugin.Protocol.Errors;
using MacroDeck.Plugin.Protocol.Handshake;
using MacroDeck.Plugin.Protocol.Serialization;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.ConfigFlow;
using MacroDeckHost.Application.Plugins.Capabilities;
using MacroDeckHost.Application.Plugins.Capabilities.Adapters;
using MacroDeckHost.Application.Plugins.Capabilities.Adapters.Actions;
using MacroDeckHost.Tests.UnitTests.TestSupport;

namespace MacroDeckHost.Tests.UnitTests.Plugins;

/// <summary>
/// An adapter whose integration id differs from its plugin id: who it is, who owns it, and which ids its
/// helpers send over the wire.
/// </summary>
[TestFixture]
internal sealed class RemotePluginIntegrationIdentityTests
{
	private const string PluginId = "com.example.plugin";
	private const string IntegrationId = "com.example.plugin.audio";

	private static RemotePluginIntegration Create(
		RecordingInner inner,
		string? integrationId,
		LocalizedText? displayName = null,
		bool configFlow = false,
		RemotePluginCapabilitySnapshot? snapshot = null)
	{
		return integrationId is null
			? RemotePluginIntegrationFactory.Create(PluginId,
				displayName ?? "Example",
				"1.0.0",
				snapshot ?? RemotePluginCapabilitySnapshot.Empty(PluginId),
				inner,
				new Connected(),
				new InMemoryPluginAssetCache(),
				false,
				configFlow,
				false)
			: RemotePluginIntegrationFactory.Create(PluginId,
				displayName ?? "Audio",
				"1.0.0",
				snapshot ?? RemotePluginCapabilitySnapshot.Empty(PluginId) with { IntegrationId = integrationId },
				inner,
				new Connected(),
				new InMemoryPluginAssetCache(),
				false,
				configFlow,
				false,
				integrationId);
	}

	[Test]
	public void A_distinct_integration_is_identified_by_its_own_id_and_owned_by_the_plugin()
	{
		var integration = Create(new RecordingInner(), IntegrationId);

		Assert.Multiple(() =>
		{
			Assert.That(integration.Id, Is.EqualTo(IntegrationId));
			Assert.That(integration.OwnerPluginId, Is.EqualTo(PluginId));
			Assert.That(integration.Name.ToString(), Is.EqualTo("Audio"));
			Assert.That(integration.Version, Is.EqualTo("1.0.0"));
		});
	}

	[Test]
	public void Without_an_integration_id_the_adapter_is_the_plugins_implicit_integration_as_before()
	{
		var integration = Create(new RecordingInner(), null);

		Assert.Multiple(() =>
		{
			Assert.That(integration.Id, Is.EqualTo(PluginId));
			Assert.That(integration.OwnerPluginId, Is.EqualTo(PluginId));
			Assert.That(integration.Name.ToString(), Is.EqualTo("Example"));
		});
	}

	[Test]
	public void A_distinct_integration_without_a_display_name_is_named_by_its_id()
	{
		var integration = Create(new RecordingInner(), IntegrationId, default(LocalizedText));

		Assert.That(integration.Name.ToString(), Is.EqualTo(IntegrationId));
	}

	[Test]
	public void The_implicit_integration_still_requires_a_display_name()
	{
		Assert.Throws<ArgumentException>(() => Create(new RecordingInner(),
			null,
			default(LocalizedText)));
	}

	[Test]
	public void A_distinct_integration_is_connected_when_its_plugin_is()
	{
		var integration = Create(new RecordingInner(), IntegrationId);

		Assert.That(integration.IsInitialized, Is.True);
	}

	[Test]
	public async Task An_action_of_a_distinct_integration_runs_on_the_plugin_and_names_the_integration()
	{
		var inner = new RecordingInner();
		var snapshot = RemotePluginCapabilitySnapshot.Empty(PluginId) with
		{
			IntegrationId = IntegrationId,
			Actions = [new RemoteActionDescriptor("set-volume", "Set volume", string.Empty, [], null, false, false)]
		};
		var integration = Create(inner, IntegrationId, snapshot: snapshot);

		var executor = integration.Actions.Single().CreateExecutor();
		await executor.ExecuteAsync(new ActionExecutionContext { Parameters = new Dictionary<string, object>() });

		Assert.Multiple(() =>
		{
			Assert.That(inner.PluginIds.Single(), Is.EqualTo(PluginId));
			Assert.That(inner.Requests.Single().Kind, Is.EqualTo(CapabilityKinds.Actions));
			Assert.That(inner.Requests.Single().LocalId, Is.EqualTo("set-volume"));
			Assert.That(inner.Requests.Single().IntegrationId, Is.EqualTo(IntegrationId));
		});
	}

	[Test]
	public async Task A_config_flow_of_a_distinct_integration_runs_on_the_plugin_and_names_the_integration()
	{
		var inner = new RecordingInner();
		var integration = Create(inner, IntegrationId, configFlow: true);

		var flow = ((IConfigFlowProvider)integration).CreateConfigFlow();
		await flow.StartAsync(new FlowContext(), CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(inner.PluginIds.Single(), Is.EqualTo(PluginId));
			Assert.That(inner.Requests.Single().Kind, Is.EqualTo(CapabilityKinds.ConfigFlow));
			Assert.That(inner.Requests.Single().IntegrationId, Is.EqualTo(IntegrationId));
		});
	}

	[Test]
	public async Task A_config_entry_call_of_a_distinct_integration_runs_on_the_plugin_and_names_the_integration()
	{
		var inner = new RecordingInner();
		var snapshot = RemotePluginCapabilitySnapshot.Empty(PluginId) with
		{
			IntegrationId = IntegrationId, AcceptedKinds = [CapabilityKinds.ConfigEntries]
		};
		var integration = Create(inner, IntegrationId, snapshot: snapshot);

		await integration.ReloadEntriesAsync();

		Assert.Multiple(() =>
		{
			Assert.That(inner.PluginIds.Single(), Is.EqualTo(PluginId));
			Assert.That(inner.Requests.Single().Kind, Is.EqualTo(CapabilityKinds.ConfigEntries));
			Assert.That(inner.Requests.Single().IntegrationId, Is.EqualTo(IntegrationId));
		});
	}

	[Test]
	public async Task The_implicit_integration_names_the_plugin_id_as_its_integration_as_before()
	{
		var inner = new RecordingInner();
		var integration = Create(inner, null, configFlow: true);

		await ((IConfigFlowProvider)integration).CreateConfigFlow().StartAsync(new FlowContext(), CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(inner.PluginIds.Single(), Is.EqualTo(PluginId));
			Assert.That(inner.Requests.Single().IntegrationId, Is.EqualTo(PluginId));
		});
	}

	private sealed class Connected : IRemotePluginConnectionState
	{
		public bool IsConnected(string pluginId)
		{
			return pluginId == PluginId;
		}
	}

	private sealed class FlowContext : IConfigFlowContext
	{
		public IOAuthSession OAuth { get; } = new OAuthSession();
	}

	private sealed class OAuthSession : IOAuthSession
	{
		public string RedirectUri => "http://127.0.0.1/callback";
		public string State => "state";
		public string? AuthorizationCode => null;
	}

	private sealed class RecordingInner : IPluginCapabilityInvoker
	{
		public List<string> PluginIds { get; } = [];

		public List<CapabilityInvokeRequest> Requests { get; } = [];

		public Task<JsonElement?> InvokeAsync(
			string pluginId,
			CapabilityInvokeRequest request,
			CancellationToken cancellationToken)
		{
			PluginIds.Add(pluginId);
			Requests.Add(request);

			object? result = request.Kind == CapabilityKinds.ConfigFlow
				? new ConfigFlowResultDto
				{
					Kind = nameof(ConfigFlowResultKind.Step),
					NextStep = new ConfigFlowStepDto { StepId = "connection", Fields = [] }
				}
				: null;

			return Task.FromResult<JsonElement?>(result is null
				? null
				: JsonSerializer.SerializeToElement(result, PluginProtocolJson.Options));
		}

		public bool TryComplete(string pluginId, ProtocolEnvelope result)
		{
			return false;
		}

		public void AbortAll(string pluginId, ProtocolError reason)
		{
		}

		public bool IsLiveActionExecute(string pluginId, string correlationId)
		{
			return false;
		}
	}
}
