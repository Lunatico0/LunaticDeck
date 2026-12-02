using System.Text.Json;
using MacroDeckHost.Application.Plugins.Capabilities;

namespace MacroDeckHost.Tests.UnitTests.Plugins;

[TestFixture]
public class IntegrationScopedInvokerTests
{
	private sealed class RecordingInvoker : IPluginCapabilityInvoker
	{
		public string? PluginId { get; private set; }

		public CapabilityInvokeRequest? Request { get; private set; }

		public Task<JsonElement?> InvokeAsync(
			string pluginId,
			CapabilityInvokeRequest request,
			CancellationToken cancellationToken)
		{
			PluginId = pluginId;
			Request = request;
			return Task.FromResult<JsonElement?>(null);
		}

		public bool TryComplete(string pluginId, MacroDeck.Plugin.Protocol.Envelope.ProtocolEnvelope result) => false;

		public void AbortAll(string pluginId, MacroDeck.Plugin.Protocol.Errors.ProtocolError reason)
		{
		}

		public bool IsLiveActionExecute(string pluginId, string correlationId) => false;
	}

	private static CapabilityInvokeRequest Request()
	{
		return new CapabilityInvokeRequest { Kind = "actions", LocalId = "toggle", Operation = "execute" };
	}

	[Test]
	public async Task It_names_the_plugin_and_the_integration_on_every_request()
	{
		var inner = new RecordingInvoker();
		var scoped = new IntegrationScopedInvoker(inner, "com.example.plugin", "com.example.plugin.second");

		await scoped.InvokeAsync("com.example.plugin", Request(), CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(inner.PluginId, Is.EqualTo("com.example.plugin"));
			Assert.That(inner.Request!.IntegrationId, Is.EqualTo("com.example.plugin.second"));
			Assert.That(inner.Request.LocalId, Is.EqualTo("toggle"));
		});
	}

	[Test]
	public async Task It_sends_to_its_own_plugin_even_when_the_caller_passes_another_id()
	{
		var inner = new RecordingInvoker();
		var scoped = new IntegrationScopedInvoker(inner, "com.example.plugin", "com.example.plugin");

		await scoped.InvokeAsync("com.example.other", Request(), CancellationToken.None);

		Assert.That(inner.PluginId, Is.EqualTo("com.example.plugin"));
	}
}
