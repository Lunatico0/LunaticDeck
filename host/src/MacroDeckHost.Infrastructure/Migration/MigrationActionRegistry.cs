using MacroDeck.Sdk.Migration;
using MacroDeckHost.Application.Integrations;
using MacroDeckHost.Application.Migration;
using MacroDeckHost.Application.Plugins.Capabilities.Adapters;
using ILogger = Serilog.ILogger;

namespace MacroDeckHost.Infrastructure.Migration;

/// <summary>
/// Finds the integration that claims a foreign action or a foreign plugin's settings, discovering the
/// capability by interface exactly as the other integration registries do (ADR 0004).
/// </summary>
/// <remarks>
/// It deliberately does <b>not</b> filter by whether the integration is enabled, which is the one place
/// this diverges from those registries. An integration with no configuration yet is disabled, and
/// migrating a foreign setup is precisely what gives it one - skipping disabled integrations here would
/// mean a fresh installation, the normal case for someone arriving from another application, could migrate
/// nothing at all.
///
/// A plugin's migration answers over the connection, so whatever integration id it names is untrusted. Each
/// plugin migration is handed out wrapped in <see cref="PluginOwnedMigration" />, which keeps only results
/// naming an integration registered for that same plugin. A built-in migration runs in process and is
/// handed out as is.
/// </remarks>
public sealed class MigrationActionRegistry : IMigrationActionRegistry
{
	private readonly IIntegrationRegistry _integrations;
	private readonly ILogger _logger;

	public MigrationActionRegistry(IIntegrationRegistry integrations, ILogger logger)
	{
		_integrations = integrations;
		_logger = logger.ForContext<MigrationActionRegistry>();
	}

	public IIntegrationMigration? FindByActionSource(MigrationSource source, string actionSource)
	{
		return string.IsNullOrWhiteSpace(actionSource)
			? null
			: Find(source,
				migration => migration.ClaimedActionSources.Contains(actionSource, StringComparer.OrdinalIgnoreCase));
	}

	public IIntegrationMigration? FindBySettingsSource(MigrationSource source, string settingsSource)
	{
		return string.IsNullOrWhiteSpace(settingsSource)
			? null
			: Find(source,
				migration => migration.ClaimedSettingsSources.Contains(settingsSource,
					StringComparer.OrdinalIgnoreCase));
	}

	public IReadOnlyList<MigrationSource> SupportedSources()
	{
		return Migrations().Select(migration => migration.Source).Distinct().Order().ToList();
	}

	private IIntegrationMigration? Find(MigrationSource source, Func<IIntegrationMigration, bool> claims)
	{
		return Migrations().Where(migration => migration.Source == source).FirstOrDefault(claims);
	}

	private IEnumerable<IIntegrationMigration> Migrations()
	{
		foreach (var provider in _integrations.Integrations.OfType<IMigrationProvider>())
		{
			foreach (var migration in provider.Migrations)
			{
				yield return provider is RemotePluginIntegration remote
					? new PluginOwnedMigration(migration, remote.OwnerPluginId, this)
					: migration;
			}
		}
	}

	/// <summary>
	/// Whether <paramref name="integrationId" /> is registered as one of <paramref name="pluginId" />'s own
	/// integrations: its implicit one, or one its session was accepted for. Read from the live registry at
	/// the moment a result arrives, so a built-in or another plugin's integration never qualifies.
	/// </summary>
	private bool IsOwnedBy(string? integrationId, string pluginId)
	{
		return !string.IsNullOrEmpty(integrationId)
			&& _integrations.Integrations.OfType<RemotePluginIntegration>()
				.Any(integration => string.Equals(integration.Id, integrationId, StringComparison.Ordinal)
					&& string.Equals(integration.OwnerPluginId, pluginId, StringComparison.Ordinal));
	}

	/// <summary>
	/// One plugin migration, answering only for integrations that plugin owns. A result naming anything
	/// else is dropped with a warning and the rest of the migration carries on: a dropped action becomes the
	/// same placeholder as one the plugin had no equivalent for, and a dropped configuration entry is simply
	/// not created.
	/// </summary>
	private sealed class PluginOwnedMigration(
		IIntegrationMigration inner,
		string pluginId,
		MigrationActionRegistry registry) : IIntegrationMigration
	{
		public MigrationSource Source => inner.Source;

		public IReadOnlyList<string> ClaimedActionSources => inner.ClaimedActionSources;

		public IReadOnlyList<string> ClaimedSettingsSources => inner.ClaimedSettingsSources;

		public async Task<ActionMigrationResult?> MigrateActionAsync(
			ForeignAction action,
			CancellationToken cancellationToken)
		{
			var result = await inner.MigrateActionAsync(action, cancellationToken).ConfigureAwait(false);
			if (result is null)
			{
				return null;
			}

			if (!registry.IsOwnedBy(result.IntegrationId, pluginId))
			{
				registry._logger.Warning("Discarded a migrated action from plugin '{PluginId}': it names integration "
					+ "'{IntegrationId}', which that plugin does not own",
					pluginId,
					result.IntegrationId);
				return null;
			}

			// A blank action id would leave the stored block to be resolved from its combined type string,
			// which can name a different integration than the one checked above.
			if (string.IsNullOrWhiteSpace(result.ActionId))
			{
				registry._logger.Warning("Discarded a migrated action from plugin '{PluginId}': it names no action",
					pluginId);
				return null;
			}

			return result;
		}

		public async Task<IReadOnlyList<MigratedConfiguration>> MigrateConfigurationAsync(
			ForeignPluginSettings settings,
			CancellationToken cancellationToken)
		{
			var entries = await inner.MigrateConfigurationAsync(settings, cancellationToken).ConfigureAwait(false);
			var owned = new List<MigratedConfiguration>(entries.Count);
			foreach (var entry in entries)
			{
				if (registry.IsOwnedBy(entry.IntegrationId, pluginId))
				{
					owned.Add(entry);
					continue;
				}

				registry._logger.Warning("Discarded a migrated configuration from plugin '{PluginId}': it names "
					+ "integration '{IntegrationId}', which that plugin does not own",
					pluginId,
					entry.IntegrationId);
			}

			return owned;
		}
	}
}
