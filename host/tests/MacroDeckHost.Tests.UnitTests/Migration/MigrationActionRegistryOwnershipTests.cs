using System.Text.Json;
using MacroDeck.Localization;
using MacroDeck.Plugin.Protocol.Capabilities;
using MacroDeck.Plugin.Protocol.Capabilities.Migration;
using MacroDeck.Plugin.Protocol.Envelope;
using MacroDeck.Plugin.Protocol.Errors;
using MacroDeck.Plugin.Protocol.Handshake;
using MacroDeck.Plugin.Protocol.Serialization;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.Migration;
using MacroDeckHost.Application.Plugins.Capabilities;
using MacroDeckHost.Application.Plugins.Capabilities.Adapters;
using MacroDeckHost.Application.Plugins.Capabilities.Adapters.Migration;
using MacroDeckHost.Infrastructure.Migration;
using MacroDeckHost.Tests.UnitTests.TestSupport;

namespace MacroDeckHost.Tests.UnitTests.Migration;

// A plugin's migration answers are untrusted: they may only name integrations that plugin owns.
[TestFixture]
public class MigrationActionRegistryOwnershipTests
{
	private const string AlphaPluginId = "com.example.alpha";
	private const string AlphaExtraId = "com.example.alpha.extra";
	private const string BetaPluginId = "com.example.beta";
	private const string BuiltInId = "com.example.builtin";

	private const string AlphaActionSource = "Alpha Plugin";
	private const string AlphaSettingsSource = "alpha_plugin";
	private const string BuiltInActionSource = "Built In Plugin";

	private FakeIntegrationRegistry _registry = null!;
	private ScriptedMigrationPlugin _alpha = null!;

	[SetUp]
	public void SetUp()
	{
		_registry = new FakeIntegrationRegistry();
		_alpha = new ScriptedMigrationPlugin();

		_registry.Add(Adapter(AlphaPluginId,
			null,
			_alpha,
			[new RemoteMigrationDescriptor(MigrationSource.MacroDeck2, [AlphaActionSource], [AlphaSettingsSource])]));
		_registry.Add(Adapter(AlphaPluginId, AlphaExtraId, _alpha, []));
		_registry.Add(Adapter(BetaPluginId, null, new ScriptedMigrationPlugin(), []));
		_registry.Add(new BuiltInMigrationIntegration());
	}

	private MigrationActionRegistry CreateRegistry()
	{
		return new MigrationActionRegistry(_registry, Serilog.Core.Logger.None);
	}

	private Task<ActionMigrationResult?> MigrateAlphaAction()
	{
		var migration = CreateRegistry().FindByActionSource(MigrationSource.MacroDeck2, AlphaActionSource);
		Assert.That(migration, Is.Not.Null);
		return migration!.MigrateActionAsync(new ForeignAction("Do", AlphaActionSource, "Do it", null, null),
			CancellationToken.None);
	}

	private Task<IReadOnlyList<MigratedConfiguration>> MigrateAlphaConfiguration()
	{
		var migration = CreateRegistry().FindBySettingsSource(MigrationSource.MacroDeck2, AlphaSettingsSource);
		Assert.That(migration, Is.Not.Null);
		return migration!.MigrateConfigurationAsync(new ForeignPluginSettings(AlphaSettingsSource,
				new Dictionary<string, string>(),
				[],
				[]),
			CancellationToken.None);
	}

	[Test]
	public async Task An_action_result_naming_another_plugin_is_discarded()
	{
		_alpha.ActionIntegrationId = BetaPluginId;

		Assert.That(await MigrateAlphaAction(), Is.Null);
	}

	[Test]
	public async Task An_action_result_naming_a_built_in_is_discarded()
	{
		_alpha.ActionIntegrationId = BuiltInId;

		Assert.That(await MigrateAlphaAction(), Is.Null);
	}

	[Test]
	public async Task An_action_result_naming_an_unregistered_integration_is_discarded()
	{
		_alpha.ActionIntegrationId = "com.example.alpha.never-accepted";

		Assert.That(await MigrateAlphaAction(), Is.Null);
	}

	[Test]
	public async Task An_action_result_with_a_blank_action_id_is_discarded()
	{
		_alpha.ActionIntegrationId = AlphaPluginId;
		_alpha.ActionId = " ";

		Assert.That(await MigrateAlphaAction(), Is.Null);
	}

	[TestCase(AlphaPluginId)]
	[TestCase(AlphaExtraId)]
	public async Task An_action_result_naming_an_integration_of_the_same_plugin_is_applied(string integrationId)
	{
		_alpha.ActionIntegrationId = integrationId;

		var result = await MigrateAlphaAction();

		Assert.That(result, Is.Not.Null);
		Assert.Multiple(() =>
		{
			Assert.That(result!.IntegrationId, Is.EqualTo(integrationId));
			Assert.That(result.ActionId, Is.EqualTo("do"));
			Assert.That(result.Label, Is.EqualTo("Do it"));
		});
	}

	[Test]
	public async Task Configuration_results_keep_only_the_entries_of_the_answering_plugin()
	{
		_alpha.ConfigurationIntegrationIds = [AlphaPluginId, BetaPluginId, AlphaExtraId, BuiltInId];

		var entries = await MigrateAlphaConfiguration();

		Assert.That(entries.Select(entry => entry.IntegrationId), Is.EqualTo(new[] { AlphaPluginId, AlphaExtraId }));
	}

	[Test]
	public async Task Configuration_results_naming_only_other_owners_are_all_discarded()
	{
		_alpha.ConfigurationIntegrationIds = [BetaPluginId, BuiltInId];

		Assert.That(await MigrateAlphaConfiguration(), Is.Empty);
	}

	[Test]
	public async Task A_built_in_migration_is_returned_unchanged()
	{
		var migration = CreateRegistry().FindByActionSource(MigrationSource.MacroDeck2, BuiltInActionSource);

		Assert.That(migration, Is.InstanceOf<BuiltInMigration>());
		var result = await migration!.MigrateActionAsync(new ForeignAction("Do", BuiltInActionSource, null, null, null),
			CancellationToken.None);
		Assert.That(result?.IntegrationId, Is.EqualTo(BuiltInId));
	}

	private static RemotePluginIntegration Adapter(
		string pluginId,
		string? integrationId,
		IPluginCapabilityInvoker invoker,
		IReadOnlyList<RemoteMigrationDescriptor> migrations)
	{
		return RemotePluginIntegrationFactory.Create(pluginId,
			LocalizedText.FromLiteral(integrationId ?? pluginId),
			"1.0.0",
			RemotePluginCapabilitySnapshot.Empty(pluginId) with { Migrations = migrations },
			invoker,
			new NeverConnected(),
			new InMemoryPluginAssetCache(),
			false,
			false,
			false,
			integrationId);
	}

	// Answers every migrate call of the plugin with whatever integration ids the test sets.
	private sealed class ScriptedMigrationPlugin : IPluginCapabilityInvoker
	{
		public string ActionIntegrationId { get; set; } = AlphaPluginId;

		public string ActionId { get; set; } = "do";

		public IReadOnlyList<string> ConfigurationIntegrationIds { get; set; } = [AlphaPluginId];

		public Task<JsonElement?> InvokeAsync(
			string pluginId,
			CapabilityInvokeRequest request,
			CancellationToken cancellationToken)
		{
			object payload = request.Operation == CapabilityOperations.Migration.MigrateAction
				? new MigrateActionResultPayload
				{
					Translated = true,
					IntegrationId = ActionIntegrationId,
					ActionId = ActionId,
					Label = "Do it",
					Parameters = new Dictionary<string, JsonElement>()
				}
				: new MigrateConfigurationResultPayload
				{
					Configurations =
					[
						.. ConfigurationIntegrationIds.Select(id => new MigratedConfigurationDto
						{
							IntegrationId = id,
							Title = id,
							Values = new Dictionary<string, JsonElement>(),
							Secrets = new Dictionary<string, MigratedSecretDto>()
						})
					]
				};

			return Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(payload, PluginProtocolJson.Options));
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

	private sealed class NeverConnected : IRemotePluginConnectionState
	{
		public bool IsConnected(string pluginId)
		{
			return false;
		}
	}

	private sealed class BuiltInMigrationIntegration : IIntegration, IMigrationProvider
	{
		public string Id => BuiltInId;
		public LocalizedText Name => Id;
		public string Version => "1.0.0";
		public IReadOnlyList<IActionDefinition> Actions => [];
		public bool IsInitialized => true;

		public Task InitializeAsync(IIntegrationContext context)
		{
			return Task.CompletedTask;
		}

		public Task ShutdownAsync()
		{
			return Task.CompletedTask;
		}

		public IReadOnlyList<IIntegrationMigration> Migrations { get; } = [new BuiltInMigration()];
	}

	private sealed class BuiltInMigration : IIntegrationMigration
	{
		public MigrationSource Source => MigrationSource.MacroDeck2;

		public IReadOnlyList<string> ClaimedActionSources => [BuiltInActionSource];

		public IReadOnlyList<string> ClaimedSettingsSources => [];

		public Task<ActionMigrationResult?> MigrateActionAsync(ForeignAction action, CancellationToken cancellationToken)
		{
			return Task.FromResult<ActionMigrationResult?>(new ActionMigrationResult(BuiltInId,
				"do",
				"Do",
				new Dictionary<string, JsonElement>()));
		}

		public Task<IReadOnlyList<MigratedConfiguration>> MigrateConfigurationAsync(
			ForeignPluginSettings settings,
			CancellationToken cancellationToken)
		{
			return Task.FromResult<IReadOnlyList<MigratedConfiguration>>([]);
		}
	}
}
