using System.Collections.Concurrent;
using System.Text.Json;
using MacroDeck.Localization;
using MacroDeck.Plugin.Packaging.Manifest;
using MacroDeck.Plugin.Protocol.Assets;
using MacroDeck.Plugin.Protocol.Capabilities;
using MacroDeck.Plugin.Protocol.Capabilities.DeviceProvider;
using MacroDeck.Plugin.Protocol.Capabilities.FolderViewProvider;
using MacroDeck.Plugin.Protocol.Capabilities.LayoutProvider;
using MacroDeck.Plugin.Protocol.Capabilities.ScreenSaverProvider;
using MacroDeck.Plugin.Protocol.Capabilities.Localization;
using MacroDeck.Plugin.Protocol.Envelope;
using MacroDeck.Plugin.Protocol.Errors;
using MacroDeck.Plugin.Protocol.Handshake;
using MacroDeck.Plugin.Protocol.Limits;
using MacroDeck.Plugin.Protocol.Serialization;
using MacroDeckHost.Application.Batteries;
using MacroDeckHost.Application.Devices;
using MacroDeckHost.Application.FolderViews;
using MacroDeckHost.Application.Layouts;
using MacroDeckHost.Application.ScreenSavers;
using MacroDeckHost.Application.Events;
using MacroDeckHost.Application.Integrations;
using MacroDeckHost.Application.Notifications;
using MacroDeckHost.Application.Plugins.Assets;
using MacroDeckHost.Application.Plugins.Capabilities.Adapters;
using MacroDeckHost.Application.Plugins.Capabilities.Adapters.Variables;
using MacroDeckHost.Application.Plugins.Capabilities.Mapping;
using MacroDeckHost.Application.Plugins.Runtime;
using MacroDeckHost.Application.Services;
using MacroDeckHost.Application.Variables;
using MacroDeckHost.Application.Widgets;
using MacroDeckHost.Application.VideoStreams;
using MacroDeck.Sdk.VideoStreams;
using MacroDeck.Sdk;
using MacroDeck.Sdk.ConfigFlow;
using MacroDeck.Sdk.Events;
using MacroDeck.Sdk.Identity;
using MacroDeck.Sdk.Profiles;
using MacroDeck.Plugin.Protocol.Capabilities.WidgetTypeProvider;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using ILogger = Serilog.ILogger;

namespace MacroDeckHost.Application.Plugins.Capabilities;

public sealed class RemotePluginIntegrationRegistrar : IRemotePluginIntegrationRegistrar, IDisposable
{
	private static readonly HashSet<string> _perItemKinds = new(StringComparer.Ordinal)
	{
		CapabilityKinds.Actions, CapabilityKinds.Variables
	};

	// Keyed by the plugin, not by an integration: they stay on the implicit integration whatever id they name.
	private static readonly HashSet<string> _pluginLevelKinds = new(StringComparer.Ordinal)
	{
		CapabilityKinds.Icons,
		CapabilityKinds.Localization,
		CapabilityKinds.BatteryProvider,
		CapabilityKinds.WidgetTypeProvider,
		CapabilityKinds.LayoutProvider,
		CapabilityKinds.DeviceProvider,
		CapabilityKinds.FolderViewProvider,
		CapabilityKinds.ScreenSaverProvider,
		CapabilityKinds.VideoStreamProvider
	};

	private readonly IPluginSessionRegistry _sessionRegistry;
	private readonly IIntegrationRegistry _integrationRegistry;
	private readonly IRemotePluginSnapshotStore _snapshotStore;
	private readonly RemotePluginSnapshotRefresher _refresher;
	private readonly IPluginCapabilityInvoker _invoker;
	private readonly IRemotePluginConnectionState _connectionState;
	private readonly IPluginAssetCache _assetCache;
	private readonly IPluginAssetReceiver _assetReceiver;
	private readonly IPluginInstallationCatalog _installationCatalog;
	private readonly IPluginManifestReader _manifestReader;
	private readonly IUserNotificationStore _userNotificationStore;
	private readonly INotificationManager? _notificationManager;
	private readonly IServiceScopeFactory _serviceScopeFactory;
	private readonly ILocalizationCatalogRegistry _localizationCatalogs;
	private readonly IPluginDeviceRegistry _deviceRegistry;
	private readonly ILayoutRegistry _layoutRegistry;
	private readonly IFolderViewRegistry _folderViewRegistry;
	private readonly IWidgetTypeRegistry _widgetTypeRegistry;
	private readonly IScreenSaverRegistry _screenSaverRegistry;
	private readonly TimeProvider _timeProvider;
	private readonly ILogger _logger;
	private readonly RemoteVariableSubscriptions? _variableSubscriptions;
	private readonly VideoStreamProviderRegistry? _videoStreamProviders;
	private readonly IVideoStreamSessionBroker? _videoStreamSessions;
	private readonly IBatteryRegistry? _batteries;

	private readonly ConcurrentDictionary<(string PluginId, string ContentHash), TaskCompletionSource<byte[]>>
		_iconWaiters
			= new();

	private readonly Lock _registrationGate = new();
	private readonly Dictionary<string, HashSet<string>> _stateUpdatesDuringRegistration = new(StringComparer.Ordinal);
	private readonly ConcurrentDictionary<string, string> _undeclaredVariablesSessions = new(StringComparer.Ordinal);

	public RemotePluginIntegrationRegistrar(
		IPluginSessionRegistry sessionRegistry,
		IIntegrationRegistry integrationRegistry,
		IRemotePluginSnapshotStore snapshotStore,
		RemotePluginSnapshotRefresher refresher,
		IPluginCapabilityInvoker invoker,
		IRemotePluginConnectionState connectionState,
		IPluginAssetCache assetCache,
		IPluginAssetReceiver assetReceiver,
		IPluginInstallationCatalog installationCatalog,
		IPluginManifestReader manifestReader,
		IUserNotificationStore userNotificationStore,
		IServiceScopeFactory serviceScopeFactory,
		ILocalizationCatalogRegistry localizationCatalogs,
		IPluginDeviceRegistry deviceRegistry,
		ILayoutRegistry layoutRegistry,
		IFolderViewRegistry folderViewRegistry,
		IWidgetTypeRegistry widgetTypeRegistry,
		IScreenSaverRegistry screenSaverRegistry,
		TimeProvider timeProvider,
		ILogger logger,
		RemoteVariableSubscriptions? variableSubscriptions = null,
		VideoStreamProviderRegistry? videoStreamProviders = null,
		IVideoStreamSessionBroker? videoStreamSessions = null,
		INotificationManager? notificationManager = null,
		IBatteryRegistry? batteries = null)
	{
		_notificationManager = notificationManager;
		_batteries = batteries;
		_videoStreamProviders = videoStreamProviders;
		_videoStreamSessions = videoStreamSessions;
		_sessionRegistry = sessionRegistry;
		_integrationRegistry = integrationRegistry;
		_snapshotStore = snapshotStore;
		_refresher = refresher;
		_invoker = invoker;
		_connectionState = connectionState;
		_assetCache = assetCache;
		_assetReceiver = assetReceiver;
		_installationCatalog = installationCatalog;
		_manifestReader = manifestReader;
		_userNotificationStore = userNotificationStore;
		_serviceScopeFactory = serviceScopeFactory;
		_localizationCatalogs = localizationCatalogs;
		_deviceRegistry = deviceRegistry;
		_layoutRegistry = layoutRegistry;
		_folderViewRegistry = folderViewRegistry;
		_widgetTypeRegistry = widgetTypeRegistry;
		_screenSaverRegistry = screenSaverRegistry;
		_timeProvider = timeProvider;
		_logger = logger;
		_variableSubscriptions = variableSubscriptions;

		_sessionRegistry.SessionEnded += OnSessionEnded;
		_assetReceiver.AssetCommitted += OnAssetCommitted;
	}

	public async Task<bool> RegisterAsync(string pluginId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(pluginId);

		var pending = new HashSet<string>(StringComparer.Ordinal);
		bool ownsRegistration;
		lock (_registrationGate)
		{
			ownsRegistration = _stateUpdatesDuringRegistration.TryAdd(pluginId, pending);
		}

		if (!ownsRegistration)
		{
			return await RegisterCoreAsync(pluginId, cancellationToken).ConfigureAwait(false);
		}

		try
		{
			var registered = await RegisterCoreAsync(pluginId, cancellationToken).ConfigureAwait(false);
			if (registered)
			{
				await ReplayStateUpdatesAsync(pluginId, pending, cancellationToken).ConfigureAwait(false);
			}

			return registered;
		}
		finally
		{
			ReleaseRegistration(pluginId, pending);
		}
	}

	public async Task ApplyStateUpdateAsync(string pluginId, string kind, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(pluginId);
		ArgumentException.ThrowIfNullOrEmpty(kind);

		// Deferred, never awaited: the registration in flight waits on describe replies and icon uploads
		// that arrive behind this state.update, and its own snapshot save would overwrite this refresh.
		lock (_registrationGate)
		{
			if (_stateUpdatesDuringRegistration.TryGetValue(pluginId, out var pending))
			{
				pending.Add(kind);
				return;
			}
		}

		await RefreshAndApplyKindInEveryIntegrationAsync(pluginId, kind, cancellationToken).ConfigureAwait(false);
	}

	// A state update names a kind, not an integration: the implicit integration and every other registered
	// integration of the plugin that serves the kind read it again.
	private async Task RefreshAndApplyKindInEveryIntegrationAsync(
		string pluginId,
		string kind,
		CancellationToken cancellationToken)
	{
		await RefreshAndApplyKindAsync(pluginId, pluginId, kind, cancellationToken).ConfigureAwait(false);

		foreach (var integrationId in OtherIntegrationIdsOf(pluginId))
		{
			if (!_snapshotStore.GetSnapshot(pluginId, integrationId).AcceptedKinds.Contains(kind, StringComparer.Ordinal))
			{
				continue;
			}

			try
			{
				await RefreshAndApplyKindAsync(pluginId, integrationId, kind, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is not (OutOfMemoryException or OperationCanceledException))
			{
				_logger.Warning(exception,
					"Could not apply the {Kind} state update to integration '{IntegrationId}' of plugin '{PluginId}'",
					kind,
					integrationId,
					pluginId);
			}
		}
	}

	private List<string> OtherIntegrationIdsOf(string pluginId)
	{
		return _integrationRegistry.Integrations
			.OfType<RemotePluginIntegration>()
			.Where(integration => string.Equals(integration.OwnerPluginId, pluginId, StringComparison.Ordinal)
				&& !string.Equals(integration.Id, pluginId, StringComparison.Ordinal))
			.Select(integration => integration.Id)
			.ToList();
	}

	private void ReleaseRegistration(string pluginId, HashSet<string> pending)
	{
		lock (_registrationGate)
		{
			if (_stateUpdatesDuringRegistration.TryGetValue(pluginId, out var current)
				&& ReferenceEquals(current, pending))
			{
				_stateUpdatesDuringRegistration.Remove(pluginId);
			}
		}
	}

	private async Task ReplayStateUpdatesAsync(
		string pluginId,
		HashSet<string> pending,
		CancellationToken cancellationToken)
	{
		while (true)
		{
			string[] kinds;
			lock (_registrationGate)
			{
				if (pending.Count == 0)
				{
					if (_stateUpdatesDuringRegistration.TryGetValue(pluginId, out var current)
						&& ReferenceEquals(current, pending))
					{
						_stateUpdatesDuringRegistration.Remove(pluginId);
					}

					return;
				}

				kinds = [.. pending];
				pending.Clear();
			}

			foreach (var kind in kinds)
			{
				try
				{
					await RefreshAndApplyKindInEveryIntegrationAsync(pluginId, kind, cancellationToken)
						.ConfigureAwait(false);
				}
				catch (Exception exception) when (exception is not (OutOfMemoryException or OperationCanceledException))
				{
					_logger.Warning(exception,
						"Could not apply the {Kind} state update plugin '{PluginId}' sent while it was registering",
						kind,
						pluginId);
				}
			}
		}
	}

	private async Task RefreshAndApplyKindAsync(
		string pluginId,
		string integrationId,
		string kind,
		CancellationToken cancellationToken)
	{
		var isImplicit = string.Equals(integrationId, pluginId, StringComparison.Ordinal);
		var result = await _refresher.RefreshKindAsync(pluginId,
				kind,
				cancellationToken,
				isImplicit ? null : integrationId)
			.ConfigureAwait(false);
		if (!result.AllSucceeded)
		{
			return;
		}

		var snapshot = result.Snapshot;
		// Re-registering replays the integration's connected event, so an unchanged inbox list is not applied.
		if (string.Equals(kind, CapabilityKinds.EmailInbox, StringComparison.Ordinal)
			&& !EmailInboxesChanged(result.Previous, snapshot))
		{
			return;
		}

		if (isImplicit
			&& string.Equals(kind, CapabilityKinds.Variables, StringComparison.Ordinal)
			&& AcceptsUndeclaredVariables(pluginId, snapshot)
			&& CurrentSessionId(pluginId) is { } sessionId)
		{
			// Kept per session: a resume or capability.declare re-registers from the negotiated kinds, and
			// the SDK sends no second announcement after a resume.
			_undeclaredVariablesSessions[pluginId] = sessionId;
			snapshot = snapshot with { AcceptedKinds = [.. snapshot.AcceptedKinds, CapabilityKinds.Variables] };
			await _snapshotStore.SaveAsync(snapshot, cancellationToken).ConfigureAwait(false);
		}

		await ApplyRefreshedSnapshotAsync(pluginId, snapshot, cancellationToken).ConfigureAwait(false);

		if (string.Equals(kind, CapabilityKinds.VirtualProfiles, StringComparison.Ordinal))
		{
			await PublishVirtualProfilesChangedAsync(integrationId,
					result.Previous?.Profiles ?? [],
					snapshot.Profiles,
					cancellationToken)
				.ConfigureAwait(false);
		}
	}

	private async Task PublishVirtualProfilesChangedAsync(
		string integrationId,
		IReadOnlyList<VirtualProfileDescriptor> previous,
		IReadOnlyList<VirtualProfileDescriptor> current,
		CancellationToken cancellationToken)
	{
		await using var serviceScope = _serviceScopeFactory.CreateAsyncScope();
		var mediator = serviceScope.ServiceProvider.GetRequiredService<IMediator>();
		await mediator.Publish(new VirtualProfilesChangedNotification(integrationId, previous, current),
				cancellationToken)
			.ConfigureAwait(false);
	}

	private static bool EmailInboxesChanged(
		RemotePluginCapabilitySnapshot? previous,
		RemotePluginCapabilitySnapshot current)
	{
		return previous is null
			|| !string.Equals(previous.EmailInboxProviderName, current.EmailInboxProviderName, StringComparison.Ordinal)
			|| !previous.EmailInboxes.SequenceEqual(current.EmailInboxes);
	}

	// The SDK declares variables per eager item, so a provider that is empty at hello never negotiated the
	// kind; a describe that answered with variables proves it serves it. Accepted without a negotiated version.
	private bool AcceptsUndeclaredVariables(string pluginId, RemotePluginCapabilitySnapshot snapshot)
	{
		if (snapshot.AcceptedKinds.Contains(CapabilityKinds.Variables, StringComparer.Ordinal)
			|| snapshot is { Variables.Count: 0, DeclaredVariables.Count: 0, SupportsVariableCatalog: false })
		{
			return false;
		}

		return _sessionRegistry.GetCapabilities(pluginId) is { } session && NeverDeclaredVariables(session);
	}

	private RemotePluginCapabilitySnapshot AcceptProbedVariables(
		string pluginId,
		string? sessionId,
		RemotePluginCapabilitySnapshot snapshot,
		IReadOnlySet<string> answered)
	{
		if (sessionId is null
			|| !answered.Contains(CapabilityKinds.Variables)
			|| !AcceptsUndeclaredVariables(pluginId, snapshot))
		{
			return snapshot;
		}

		_undeclaredVariablesSessions[pluginId] = sessionId;
		return snapshot with { AcceptedKinds = [.. snapshot.AcceptedKinds, CapabilityKinds.Variables] };
	}

	private static bool NeverDeclaredVariables(PluginSessionCapabilities session)
	{
		return !session.Capabilities.ContainsKey(CapabilityKinds.Variables)
			&& session.DeclaredCapabilities.All(capability =>
				!string.Equals(capability.Kind, CapabilityKinds.Variables, StringComparison.Ordinal));
	}

	private string? CurrentSessionId(string pluginId)
	{
		return _sessionRegistry.Snapshot()
			.FirstOrDefault(session => string.Equals(session.PluginId, pluginId, StringComparison.Ordinal))
			?.SessionId;
	}

	private bool AcceptedVariablesInCurrentSession(string pluginId, PluginSessionCapabilities session)
	{
		return _undeclaredVariablesSessions.TryGetValue(pluginId, out var acceptedIn)
			&& NeverDeclaredVariables(session)
			&& string.Equals(acceptedIn, CurrentSessionId(pluginId), StringComparison.Ordinal);
	}

	private async Task<bool> RegisterCoreAsync(string pluginId, CancellationToken cancellationToken)
	{
		var capabilities = _sessionRegistry.GetCapabilities(pluginId);
		if (capabilities is null)
		{
			_logger.Warning("Cannot register plugin '{PluginId}': it has no session", pluginId);
			return false;
		}

		var acceptedKinds = capabilities.Capabilities
			.Where(pair => pair.Value.Accepted)
			.Select(pair => pair.Key)
			.ToList();

		if (AcceptedVariablesInCurrentSession(pluginId, capabilities))
		{
			acceptedKinds.Add(CapabilityKinds.Variables);
		}

		// Without negotiated integrations every declared capability belongs to the implicit integration.
		var acceptedIntegrations = _sessionRegistry.GetAcceptedIntegrations(pluginId);
		var implicitDeclared = capabilities.DeclaredCapabilities;
		var otherDeclared = new Dictionary<string, List<DeclaredCapability>>(StringComparer.Ordinal);
		var negotiatedKinds = acceptedKinds;
		if (acceptedIntegrations is not null)
		{
			implicitDeclared = PartitionByIntegration(pluginId,
				capabilities.DeclaredCapabilities,
				acceptedIntegrations,
				otherDeclared);
			acceptedKinds = NarrowToImplicitKinds(acceptedKinds, capabilities.DeclaredCapabilities, implicitDeclared);
		}

		var conflicts = Validate(pluginId, implicitDeclared, acceptedKinds);
		if (conflicts.Count > 0)
		{
			await RejectAsync(pluginId,
					DisplayNameOf(pluginId),
					IntegrationRegistrationResult.Invalid(conflicts),
					cancellationToken)
				.ConfigureAwait(false);
			return false;
		}

		var probeVariables = !acceptedKinds.Contains(CapabilityKinds.Variables) && NeverDeclaredVariables(capabilities);
		var sessionId = probeVariables ? CurrentSessionId(pluginId) : null;

		var hadPriorSnapshot = _snapshotStore.Has(pluginId);
		var refreshResult = await _refresher.RefreshAsync(pluginId,
				acceptedKinds,
				cancellationToken,
				probeVariables ? [CapabilityKinds.Variables] : null,
				probeVariables
					? (snapshot, answered) => AcceptProbedVariables(pluginId, sessionId, snapshot, answered)
					: null)
			.ConfigureAwait(false);

		if (refreshResult.TimedOutProbes.Count > 0)
		{
			_logger.Information("Plugin '{PluginId}' did not answer a describe of {Kinds} within {Timeout}; "
				+ "its variables stay unavailable until it registers again",
				pluginId,
				refreshResult.TimedOutProbes,
				RemotePluginSnapshotRefresher.ProbeTimeout);
		}

		if (!refreshResult.AllSucceeded && !hadPriorSnapshot)
		{
			// No fallback to retain - a transient failure here must not silently register an adapter
			// whose declared catalogue the host never actually saw. See section C's describe-failure rule.
			var reason = $"Failed to describe: {string.Join(", ", refreshResult.FailedKinds)}.";
			await RejectAsync(pluginId,
					DisplayNameOf(pluginId),
					new IntegrationRegistrationResult(false,
						IntegrationRegistrationFailure.InvalidCapabilityIds,
						[new CapabilityIdConflict(pluginId, "Capability", string.Empty, reason)]),
					cancellationToken)
				.ConfigureAwait(false);
			return false;
		}

		var displayName = DisplayNameOf(pluginId);
		var version = ResolveVersion(pluginId);
		var snapshot = await ResolveIconBytesAsync(refreshResult.Snapshot, cancellationToken).ConfigureAwait(false);

		var adapter = RemotePluginIntegrationFactory.Create(pluginId,
			displayName,
			version,
			snapshot,
			_invoker,
			_connectionState,
			_assetCache,
			snapshot.IconBytes.Length > 0,
			acceptedKinds.Contains(CapabilityKinds.ConfigFlow),
			refreshResult.Snapshot.HasDynamicEventOptions);
		adapter.VariableSubscriptions = _variableSubscriptions;

		var registration = await _integrationRegistry.RegisterAsync(adapter,
				IntegrationOrigin.Plugin,
				OwnedBy(pluginId))
			.ConfigureAwait(false);

		if (!registration.Registered)
		{
			await RejectAsync(pluginId, displayName, registration, cancellationToken).ConfigureAwait(false);
			return false;
		}

		await PublishStateChangedAsync(pluginId, cancellationToken).ConfigureAwait(false);

		if (acceptedKinds.Contains(CapabilityKinds.BatteryProvider))
		{
			_batteries?.SetProviderName(pluginId,
				string.IsNullOrWhiteSpace(snapshot.BatteryProviderName) ? displayName : snapshot.BatteryProviderName);
		}

		if (acceptedKinds.Contains(CapabilityKinds.Localization))
		{
			await RegisterLocalizationCatalogAsync(pluginId, cancellationToken).ConfigureAwait(false);
		}

		// Widget types before layouts, folder views and devices: a folder view or a virtual profile may
		// name one of the plugin's own widget types, and it must already resolve by the time those
		// register.
		if (acceptedKinds.Contains(CapabilityKinds.WidgetTypeProvider))
		{
			await RegisterProviderWidgetTypesAsync(pluginId, cancellationToken).ConfigureAwait(false);
		}

		// Layouts before devices: a device that references one of the plugin's own layouts must be able
		// to resolve it on this very reconnect, not only after some later re-registration.
		if (acceptedKinds.Contains(CapabilityKinds.LayoutProvider))
		{
			await RegisterProviderLayoutsAsync(pluginId, cancellationToken).ConfigureAwait(false);
		}

		if (acceptedKinds.Contains(CapabilityKinds.DeviceProvider))
		{
			await RegisterProviderDevicesAsync(pluginId, cancellationToken).ConfigureAwait(false);
		}

		if (acceptedKinds.Contains(CapabilityKinds.FolderViewProvider))
		{
			await RegisterProviderFolderViewsAsync(pluginId, cancellationToken).ConfigureAwait(false);
		}

		if (acceptedKinds.Contains(CapabilityKinds.ScreenSaverProvider))
		{
			await RegisterProviderScreenSaversAsync(pluginId, cancellationToken).ConfigureAwait(false);
		}

		var registeredOthers = acceptedIntegrations is null
			? []
			: await RegisterOtherIntegrationsAsync(pluginId,
					acceptedIntegrations,
					otherDeclared,
					negotiatedKinds,
					version,
					cancellationToken)
				.ConfigureAwait(false);
		await UnregisterStaleIntegrationsAsync(pluginId, registeredOthers, cancellationToken).ConfigureAwait(false);

		return true;
	}

	// Splits the declarations by the integration they name. The plugin id, no id or a plugin-level kind is
	// the implicit integration; an id the negotiation did not accept is dropped, not the whole plugin.
	private List<DeclaredCapability> PartitionByIntegration(
		string pluginId,
		IReadOnlyList<DeclaredCapability> declared,
		IReadOnlyList<DeclaredIntegration> acceptedIntegrations,
		Dictionary<string, List<DeclaredCapability>> otherDeclared)
	{
		var accepted = acceptedIntegrations.Select(integration => integration.Id).ToHashSet(StringComparer.Ordinal);
		var implicitDeclared = new List<DeclaredCapability>();

		foreach (var capability in declared)
		{
			if (string.IsNullOrEmpty(capability.IntegrationId)
				|| string.Equals(capability.IntegrationId, pluginId, StringComparison.Ordinal)
				|| _pluginLevelKinds.Contains(capability.Kind))
			{
				implicitDeclared.Add(capability);
				continue;
			}

			if (!accepted.Contains(capability.IntegrationId))
			{
				_logger.Warning("Dropped the {Kind} capability '{LocalId}' of plugin '{PluginId}': "
					+ "it names integration '{IntegrationId}', which was not accepted",
					capability.Kind,
					capability.LocalId,
					pluginId,
					capability.IntegrationId);
				continue;
			}

			if (!otherDeclared.TryGetValue(capability.IntegrationId, out var group))
			{
				group = [];
				otherDeclared[capability.IntegrationId] = group;
			}

			group.Add(capability);
		}

		return implicitDeclared;
	}

	// A kind only another integration declares is not described on the implicit one.
	private static List<string> NarrowToImplicitKinds(
		List<string> acceptedKinds,
		IReadOnlyList<DeclaredCapability> declared,
		IReadOnlyList<DeclaredCapability> implicitDeclared)
	{
		return acceptedKinds
			.Where(kind => _pluginLevelKinds.Contains(kind)
				|| !declared.Any(capability => string.Equals(capability.Kind, kind, StringComparison.Ordinal))
				|| implicitDeclared.Any(capability => string.Equals(capability.Kind, kind, StringComparison.Ordinal)))
			.ToList();
	}

	private async Task<HashSet<string>> RegisterOtherIntegrationsAsync(
		string pluginId,
		IReadOnlyList<DeclaredIntegration> acceptedIntegrations,
		Dictionary<string, List<DeclaredCapability>> otherDeclared,
		IReadOnlyCollection<string> negotiatedKinds,
		string version,
		CancellationToken cancellationToken)
	{
		var registered = new HashSet<string>(StringComparer.Ordinal);

		foreach (var integration in acceptedIntegrations)
		{
			if (string.Equals(integration.Id, pluginId, StringComparison.Ordinal) || registered.Contains(integration.Id))
			{
				continue;
			}

			try
			{
				if (await RegisterOtherIntegrationAsync(pluginId,
						integration,
						otherDeclared.GetValueOrDefault(integration.Id) ?? [],
						negotiatedKinds,
						version,
						cancellationToken)
					.ConfigureAwait(false))
				{
					registered.Add(integration.Id);
				}
			}
			catch (Exception exception) when (exception is not (OutOfMemoryException or OperationCanceledException))
			{
				_logger.Warning(exception,
					"Could not register integration '{IntegrationId}' of plugin '{PluginId}'",
					integration.Id,
					pluginId);
			}
		}

		return registered;
	}

	// A failure here rejects only this integration: the plugin and its other integrations stay registered.
	private async Task<bool> RegisterOtherIntegrationAsync(
		string pluginId,
		DeclaredIntegration integration,
		IReadOnlyList<DeclaredCapability> declared,
		IReadOnlyCollection<string> negotiatedKinds,
		string version,
		CancellationToken cancellationToken)
	{
		var integrationId = integration.Id;
		var kinds = negotiatedKinds
			.Where(kind => declared.Any(capability => string.Equals(capability.Kind, kind, StringComparison.Ordinal)))
			.ToList();

		var conflicts = new List<CapabilityIdConflict>();
		ValidateDeclarations(conflicts, integrationId, declared, kinds);
		if (conflicts.Count > 0)
		{
			_logger.Warning("Did not register integration '{IntegrationId}' of plugin '{PluginId}': {Reason}",
				integrationId,
				pluginId,
				IntegrationRegistrationResult.Invalid(conflicts).Describe());
			return false;
		}

		var hadPriorSnapshot = _snapshotStore.Has(pluginId, integrationId);
		var refreshResult = await _refresher.RefreshAsync(pluginId,
				kinds,
				cancellationToken,
				integrationId: integrationId)
			.ConfigureAwait(false);

		if (!refreshResult.AllSucceeded && !hadPriorSnapshot)
		{
			_logger.Warning("Did not register integration '{IntegrationId}' of plugin '{PluginId}': "
				+ "failed to describe {Kinds}",
				integrationId,
				pluginId,
				refreshResult.FailedKinds);
			return false;
		}

		var snapshot = refreshResult.Snapshot;
		var adapter = RemotePluginIntegrationFactory.Create(pluginId,
			LocalizedText.FromLiteral(string.IsNullOrWhiteSpace(integration.DisplayName)
				? integrationId
				: integration.DisplayName),
			version,
			snapshot,
			_invoker,
			_connectionState,
			_assetCache,
			false,
			kinds.Contains(CapabilityKinds.ConfigFlow),
			snapshot.HasDynamicEventOptions,
			integrationId);
		adapter.VariableSubscriptions = _variableSubscriptions;

		var registration = await _integrationRegistry.RegisterAsync(adapter,
				IntegrationOrigin.Plugin,
				OwnedBy(pluginId))
			.ConfigureAwait(false);

		if (!registration.Registered)
		{
			_logger.Warning("Did not register integration '{IntegrationId}' of plugin '{PluginId}': {Reason}",
				integrationId,
				pluginId,
				registration.Describe());
			return false;
		}

		await PublishStateChangedAsync(integrationId, cancellationToken).ConfigureAwait(false);
		return true;
	}

	// An integration a previous session registered and this one no longer has is withdrawn.
	private async Task UnregisterStaleIntegrationsAsync(
		string pluginId,
		HashSet<string> keep,
		CancellationToken cancellationToken)
	{
		foreach (var integrationId in OtherIntegrationIdsOf(pluginId))
		{
			if (keep.Contains(integrationId))
			{
				continue;
			}

			await _integrationRegistry.UnregisterAsync(integrationId).ConfigureAwait(false);
			await PublishCatalogChangedAsync(integrationId, cancellationToken).ConfigureAwait(false);
		}
	}

	public async Task<bool> RegisterAsync(
		string pluginId,
		string sessionId,
		IPluginConnection connection,
		CancellationToken cancellationToken = default)
	{
		if (!await RegisterAsync(pluginId, cancellationToken).ConfigureAwait(false))
		{
			return false;
		}

		if (_videoStreamProviders is not null
			&& _sessionRegistry.GetCapabilities(pluginId)?.Capabilities is { } capabilities
			&& capabilities.TryGetValue(CapabilityKinds.VideoStreamProvider, out var negotiated)
			&& negotiated.Accepted)
		{
			try
			{
				await _videoStreamProviders.AttachRemoteAsync(pluginId, sessionId, connection).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				_logger.Warning(exception,
					"Could not read the video stream providers of plugin '{PluginId}' after it connected",
					pluginId);
			}
		}

		return true;
	}

	// The localization catalog deliberately outlives the adapter: a tree still on a deck references it
	// while the plugin is only disconnected, and a client without the scope paints raw keys.
	public async Task UnregisterAsync(string pluginId, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(pluginId);

		// WidgetTypeProviderHost.StopAsync, FolderViewProviderHost.StopAsync and LayoutProviderHost.StopAsync
		// only ever run from IntegrationLifecycle, which this path - uninstall among its callers - does not
		// go through. Without withdrawing them here, a plugin's widget types, folder views and layouts would
		// all survive its uninstall until the next host restart.
		await _widgetTypeRegistry.UnregisterAll(pluginId, cancellationToken).ConfigureAwait(false);
		await _folderViewRegistry.UnregisterAll(pluginId, cancellationToken).ConfigureAwait(false);
		await _screenSaverRegistry.UnregisterAll(pluginId, cancellationToken).ConfigureAwait(false);
		await _layoutRegistry.UnregisterAll(pluginId, cancellationToken).ConfigureAwait(false);
		_videoStreamSessions?.CloseOwner(pluginId, VideoStreamSessionReason.ProviderRemoved, true);
		_videoStreamProviders?.RemoveOwner(pluginId);
		_notificationManager?.CloseOwner(pluginId);

		foreach (var integrationId in OtherIntegrationIdsOf(pluginId))
		{
			await _integrationRegistry.UnregisterAsync(integrationId).ConfigureAwait(false);
		}

		await _integrationRegistry.UnregisterAsync(pluginId).ConfigureAwait(false);
	}

	public async Task ForgetAsync(string pluginId, CancellationToken cancellationToken = default)
	{
		await UnregisterForGoodAsync(pluginId, cancellationToken).ConfigureAwait(false);
		await RemoveVariablesAsync(pluginId, cancellationToken).ConfigureAwait(false);

		var scope = LocalizationScope.ForPlugin(pluginId);
		if (_localizationCatalogs.Unregister(scope))
		{
			await PublishLocalizationCatalogChangedAsync(scope, cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task RemoveVariablesAsync(string pluginId, CancellationToken cancellationToken)
	{
		var loggedId = pluginId.Replace("\r", string.Empty).Replace("\n", string.Empty);
		try
		{
			await using var scope = _serviceScopeFactory.CreateAsyncScope();
			var bindings = scope.ServiceProvider.GetRequiredService<IVariableBindingService>();
			var result = await bindings.RemoveIntegrationAsync(pluginId, cancellationToken).ConfigureAwait(false);
			if (!result.Success)
			{
				_logger.Warning(
					"Removed the variables of uninstalled plugin '{PluginId}' but not all of its bindings: {Error}",
					loggedId,
					result.ErrorMessage);
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException
			&& !cancellationToken.IsCancellationRequested)
		{
			_logger.Error(exception, "Failed to remove the variables of uninstalled plugin '{PluginId}'", loggedId);
		}
	}

	public async Task RefreshLocalizationCatalogsAsync(CancellationToken cancellationToken = default)
	{
		foreach (var scope in _localizationCatalogs.Scopes)
		{
			if (LocalizationScope.PluginIdOf(scope) is { } pluginId)
			{
				await RegisterLocalizationCatalogAsync(pluginId, cancellationToken).ConfigureAwait(false);
			}
		}
	}

	// Reads back what the provider already has, so a plugin that reconnects mid-session does not have to
	// wait for its own discovery to run again before its hardware reappears. Best-effort for the same
	// reason the localization catalog below is: a failure here must not unregister the plugin, and the
	// provider's own register calls remain the primary path.
	// Same best-effort treatment as RegisterProviderDevicesAsync below: a failure here must not
	// unregister the plugin, and the provider's own register/unregister callbacks remain the primary
	// path (see PluginCallbackRouter's HostApis.Layouts branch).
	private async Task RegisterProviderLayoutsAsync(string pluginId, CancellationToken cancellationToken)
	{
		try
		{
			var data = await _invoker.InvokeAsync(pluginId,
					new CapabilityInvokeRequest
					{
						Kind = CapabilityKinds.LayoutProvider,
						LocalId = ProviderCapabilityId.LocalId,
						Operation = CapabilityOperations.LayoutProvider.Layouts
					},
					cancellationToken)
				.ConfigureAwait(false);

			var result = data?.Deserialize<LayoutProviderLayoutsResult>(PluginProtocolJson.Options);
			if (result is null)
			{
				return;
			}

			foreach (var layout in result.Layouts)
			{
				try
				{
					await _layoutRegistry.Register(pluginId,
							LayoutDescriptorMapper.ToDescriptor(layout),
							cancellationToken)
						.ConfigureAwait(false);
				}
				catch (ArgumentException exception)
				{
					_logger.Warning(exception,
						"Rejected a layout declared by plugin '{PluginId}' after it connected",
						pluginId);
				}
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			_logger.Warning(exception,
				"Could not read the layouts of plugin '{PluginId}' after it connected",
				pluginId);
		}
	}

	// Same best-effort treatment as RegisterProviderLayoutsAsync: a failure here must not unregister the
	// plugin, and the provider's own register/unregister callbacks remain the primary path (see
	// PluginCallbackRouter's HostApis.FolderViews branch). A folder that selected a view this read did not
	// recover simply shows the placeholder until the provider registers it again - it is never reset.
	private async Task RegisterProviderFolderViewsAsync(string pluginId, CancellationToken cancellationToken)
	{
		try
		{
			var data = await _invoker.InvokeAsync(pluginId,
					new CapabilityInvokeRequest
					{
						Kind = CapabilityKinds.FolderViewProvider,
						LocalId = ProviderCapabilityId.LocalId,
						Operation = CapabilityOperations.FolderViewProvider.FolderViews
					},
					cancellationToken)
				.ConfigureAwait(false);

			var result = data?.Deserialize<FolderViewProviderFolderViewsResult>(PluginProtocolJson.Options);
			if (result is null)
			{
				return;
			}

			foreach (var folderView in result.FolderViews)
			{
				try
				{
					await _folderViewRegistry.Register(pluginId,
							FolderViewDescriptorMapper.ToDescriptor(folderView),
							cancellationToken)
						.ConfigureAwait(false);
				}
				catch (ArgumentException exception)
				{
					_logger.Warning(exception,
						"Rejected a folder view declared by plugin '{PluginId}' after it connected",
						pluginId);
				}
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			_logger.Warning(exception,
				"Could not read the folder views of plugin '{PluginId}' after it connected",
				pluginId);
		}
	}

	private async Task RegisterProviderScreenSaversAsync(string pluginId, CancellationToken cancellationToken)
	{
		try
		{
			var data = await _invoker.InvokeAsync(pluginId,
					new CapabilityInvokeRequest
					{
						Kind = CapabilityKinds.ScreenSaverProvider,
						LocalId = ProviderCapabilityId.LocalId,
						Operation = CapabilityOperations.ScreenSaverProvider.ScreenSavers
					},
					cancellationToken)
				.ConfigureAwait(false);

			var result = data?.Deserialize<ScreenSaverProviderScreenSaversResult>(PluginProtocolJson.Options);
			if (result is null)
			{
				return;
			}

			foreach (var screenSaver in result.ScreenSavers)
			{
				try
				{
					await _screenSaverRegistry.Register(pluginId,
							ScreenSaverDescriptorMapper.ToDescriptor(screenSaver),
							cancellationToken)
						.ConfigureAwait(false);
				}
				catch (ArgumentException exception)
				{
					_logger.Warning(exception,
						"Rejected a screensaver declared by plugin '{PluginId}' after it connected",
						pluginId);
				}
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			_logger.Warning(exception,
				"Could not read the screensavers of plugin '{PluginId}' after it connected",
				pluginId);
		}
	}

	// Same best-effort treatment as RegisterProviderLayoutsAsync: a failure here must not unregister the
	// plugin, and the provider's own register/unregister callbacks remain the primary path (see
	// PluginCallbackRouter's HostApis.WidgetTypes branch). A widget already placed with one of the types
	// this read did not recover simply has nothing to draw it until the provider registers it again - it
	// is never reset.
	private async Task RegisterProviderWidgetTypesAsync(string pluginId, CancellationToken cancellationToken)
	{
		try
		{
			var data = await _invoker.InvokeAsync(pluginId,
					new CapabilityInvokeRequest
					{
						Kind = CapabilityKinds.WidgetTypeProvider,
						LocalId = ProviderCapabilityId.LocalId,
						Operation = CapabilityOperations.WidgetTypeProvider.WidgetTypes
					},
					cancellationToken)
				.ConfigureAwait(false);

			var result = data?.Deserialize<WidgetTypeProviderWidgetTypesResult>(PluginProtocolJson.Options);
			if (result is null)
			{
				return;
			}

			foreach (var widgetType in result.WidgetTypes)
			{
				try
				{
					await _widgetTypeRegistry.Register(pluginId,
							WidgetTypeDescriptorMapper.ToDescriptor(widgetType),
							cancellationToken)
						.ConfigureAwait(false);
				}
				catch (ArgumentException exception)
				{
					_logger.Warning(exception,
						"Rejected a widget type declared by plugin '{PluginId}' after it connected",
						pluginId);
				}
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			_logger.Warning(exception,
				"Could not read the widget types of plugin '{PluginId}' after it connected",
				pluginId);
		}
	}

	private async Task RegisterProviderDevicesAsync(string pluginId, CancellationToken cancellationToken)
	{
		try
		{
			var data = await _invoker.InvokeAsync(pluginId,
					new CapabilityInvokeRequest
					{
						Kind = CapabilityKinds.DeviceProvider,
						LocalId = ProviderCapabilityId.LocalId,
						Operation = CapabilityOperations.DeviceProvider.Devices
					},
					cancellationToken)
				.ConfigureAwait(false);

			var result = data?.Deserialize<DeviceProviderDevicesResult>(PluginProtocolJson.Options);
			if (result is null)
			{
				return;
			}

			foreach (var device in result.Devices)
			{
				await _deviceRegistry
					.RegisterAsync(pluginId, DeviceDescriptorMapper.ToDescriptor(device), cancellationToken)
					.ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			_logger.Warning(exception,
				"Could not read the devices of plugin '{PluginId}' after it connected",
				pluginId);
		}
	}

	// Best-effort and never throws: a plugin's localization catalog is a secondary capability layered on
	// top of RegisterAsync's main adapter registration, so a describe/catalog failure or a limit
	// violation here must leave the plugin itself registered and its other capabilities untouched - it
	// is only logged and the scope is left as it was (absent on first registration, unchanged on a
	// refresh that failed).
	private async Task RegisterLocalizationCatalogAsync(string pluginId, CancellationToken cancellationToken)
	{
		var scope = LocalizationScope.ForPlugin(pluginId);

		try
		{
			var describeData = await _invoker.InvokeAsync(pluginId,
					new CapabilityInvokeRequest
					{
						Kind = CapabilityKinds.Localization,
						LocalId = ProviderCapabilityId.LocalId,
						Operation = CapabilityOperations.Localization.Describe
					},
					cancellationToken)
				.ConfigureAwait(false);

			var describe = describeData?.Deserialize<LocalizationDescribeResult>(PluginProtocolJson.Options);
			if (describe is null)
			{
				return;
			}

			if (!string.Equals(describe.Scope, scope, StringComparison.Ordinal))
			{
				_logger.Warning("Rejected the localization catalog declared by plugin '{PluginId}': it claimed scope "
					+ "'{ClaimedScope}' instead of its own '{OwnScope}'",
					pluginId,
					describe.Scope,
					scope);
				return;
			}

			if (describe.Cultures.Count == 0 || describe.Cultures.Count > ProtocolLimits.MaxLocalizationCultures)
			{
				_logger.Warning(
					"Rejected the localization catalog declared by plugin '{PluginId}': it declared {Count} "
					+ "cultures, the limit is {Limit}",
					pluginId,
					describe.Cultures.Count,
					ProtocolLimits.MaxLocalizationCultures);
				return;
			}

			var activeCulture = await ResolveActiveCultureAsync(cancellationToken).ConfigureAwait(false);
			var declaredCultures = new HashSet<string>(describe.Cultures, StringComparer.OrdinalIgnoreCase);
			var culturesToFetch = LocalizationCultureChain.For(activeCulture, describe.DefaultCulture)
				.Where(declaredCultures.Contains)
				.ToList();

			var templatesByCulture =
				new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

			foreach (var culture in culturesToFetch)
			{
				var catalogData = await _invoker.InvokeAsync(pluginId,
						new CapabilityInvokeRequest
						{
							Kind = CapabilityKinds.Localization,
							LocalId = ProviderCapabilityId.LocalId,
							Operation = CapabilityOperations.Localization.Catalog,
							Arguments = new LocalizationCatalogArguments { Culture = culture }
						},
						cancellationToken)
					.ConfigureAwait(false);

				var catalogResult = catalogData?.Deserialize<LocalizationCatalogResult>(PluginProtocolJson.Options);
				if (catalogResult is null)
				{
					continue;
				}

				if (!TryValidateCatalogEntries(catalogResult, out var invalidReason))
				{
					_logger.Warning("Rejected the localization catalog declared by plugin '{PluginId}' for culture "
						+ "'{Culture}': {Reason}",
						pluginId,
						culture,
						invalidReason);
					return;
				}

				templatesByCulture[catalogResult.Culture] = catalogResult.Entries;
			}

			if (templatesByCulture.Count == 0)
			{
				return;
			}

			var keys = templatesByCulture.Values
				.SelectMany(templates => templates.Keys)
				.Distinct(StringComparer.Ordinal)
				.ToList();

			_localizationCatalogs.Register(new LocalizationCatalog(scope, describe.DefaultCulture, templatesByCulture));

			await PublishLocalizationCatalogChangedAsync(scope, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is RemoteCapabilityException or OperationCanceledException)
		{
			_logger.Warning(exception, "Failed to fetch a localization catalog from plugin '{PluginId}'", pluginId);
		}
	}

	private static bool TryValidateCatalogEntries(LocalizationCatalogResult catalog, out string reason)
	{
		if (catalog.Entries.Count > ProtocolLimits.MaxLocalizationEntries)
		{
			reason =
				$"{catalog.Entries.Count} entries exceeds the limit of {ProtocolLimits.MaxLocalizationEntries}";
			return false;
		}

		foreach (var entry in catalog.Entries)
		{
			if (entry.Key.Length > ProtocolLimits.MaxLocalizationKeyLength)
			{
				reason = $"key '{entry.Key}' exceeds {ProtocolLimits.MaxLocalizationKeyLength} characters";
				return false;
			}

			if (entry.Value.Length > ProtocolLimits.MaxLocalizationValueLength)
			{
				reason = $"the value for key '{entry.Key}' exceeds {ProtocolLimits.MaxLocalizationValueLength} "
					+ "characters";
				return false;
			}
		}

		reason = string.Empty;
		return true;
	}

	private async Task<string> ResolveActiveCultureAsync(CancellationToken cancellationToken)
	{
		await using var scope = _serviceScopeFactory.CreateAsyncScope();
		var preferences = scope.ServiceProvider.GetRequiredService<IAppPreferenceService>();
		var settings = await preferences.GetLocalization().ConfigureAwait(false);
		return settings.Culture;
	}

	private async Task PublishLocalizationCatalogChangedAsync(string scope, CancellationToken cancellationToken)
	{
		await using var serviceScope = _serviceScopeFactory.CreateAsyncScope();
		var mediator = serviceScope.ServiceProvider.GetRequiredService<IMediator>();
		await mediator.Publish(new LocalizationCatalogChangedNotification(scope), cancellationToken)
			.ConfigureAwait(false);
	}

	public async Task ApplyRefreshedSnapshotAsync(
		string pluginId,
		RemotePluginCapabilitySnapshot snapshot,
		CancellationToken cancellationToken = default)
	{
		// The snapshot names the integration it describes; none means the plugin's implicit integration.
		var integrationId = string.IsNullOrEmpty(snapshot.IntegrationId) ? pluginId : snapshot.IntegrationId;
		var current = _integrationRegistry.Integrations
			.FirstOrDefault(integration => string.Equals(integration.Id, integrationId, StringComparison.Ordinal));

		if (current is null)
		{
			return;
		}

		var adapter = RemotePluginIntegrationFactory.Create(pluginId,
			current.Name,
			current.Version,
			snapshot,
			_invoker,
			_connectionState,
			_assetCache,
			current is IIntegrationIconProvider,
			current is IConfigFlowProvider,
			current is IDynamicEventOptionsProvider,
			integrationId);
		adapter.VariableSubscriptions = _variableSubscriptions;

		var registration = await _integrationRegistry.RegisterAsync(adapter,
				IntegrationOrigin.Plugin,
				OwnedBy(pluginId))
			.ConfigureAwait(false);

		if (registration.Registered)
		{
			await PublishStateChangedAsync(integrationId, cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task<RemotePluginCapabilitySnapshot> ResolveIconBytesAsync(
		RemotePluginCapabilitySnapshot snapshot,
		CancellationToken cancellationToken)
	{
		if (!snapshot.HasIcon)
		{
			return snapshot;
		}

		if (string.Equals(snapshot.IconContentHash, snapshot.IconBytesContentHash, StringComparison.Ordinal)
			&& snapshot.IconBytes.Length > 0)
		{
			return snapshot;
		}

		var bytes = await WaitForIconAsync(snapshot.PluginId, snapshot.IconContentHash, cancellationToken)
			.ConfigureAwait(false);

		if (bytes is null)
		{
			// The wait gave up - IconBytes/IconBytesContentHash, if set at all, are known stale (the
			// mismatch check above already ruled out them matching IconContentHash), so they are cleared
			// rather than left in place. The caller reads IconBytes.Length alone to decide hasIcon; a
			// stale non-empty array from an icon this describe superseded must not read as "arrived".
			return snapshot with { IconBytes = [], IconBytesContentHash = string.Empty };
		}

		var updated = snapshot with { IconBytes = bytes, IconBytesContentHash = snapshot.IconContentHash };
		await _snapshotStore.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
		return updated;
	}

	private async Task<byte[]?> WaitForIconAsync(
		string pluginId,
		string contentHash,
		CancellationToken cancellationToken)
	{
		if (_assetCache.TryRead(contentHash, out var cached, out _))
		{
			return cached;
		}

		var key = (pluginId, contentHash);
		var completion = _iconWaiters.GetOrAdd(key,
			static _ => new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously));

		try
		{
			var timeoutTask = Task.Delay(ProtocolTimeouts.AssetUpload, _timeProvider, cancellationToken);
			var winner = await Task.WhenAny(completion.Task, timeoutTask).ConfigureAwait(false);
			return winner == completion.Task ? await completion.Task.ConfigureAwait(false) : null;
		}
		finally
		{
			_iconWaiters.TryRemove(key, out _);
		}
	}

	private void OnAssetCommitted(object? sender, AssetCommittedEventArgs e)
	{
		if (!string.Equals(e.Kind, AssetKinds.Icon, StringComparison.Ordinal))
		{
			return;
		}

		if (_iconWaiters.TryGetValue((e.PluginId, e.ContentHash), out var waiter))
		{
			waiter.TrySetResult(e.Bytes);
		}

		_ = HandleIconCommittedAsync(e);
	}

	private async Task HandleIconCommittedAsync(AssetCommittedEventArgs e)
	{
		try
		{
			var snapshot = _snapshotStore.GetSnapshot(e.PluginId) with
			{
				IconBytes = e.Bytes, IconMimeType = e.MimeType, IconBytesContentHash = e.ContentHash
			};
			await _snapshotStore.SaveAsync(snapshot, CancellationToken.None).ConfigureAwait(false);

			var current = _integrationRegistry.Integrations
				.FirstOrDefault(integration => string.Equals(integration.Id, e.PluginId, StringComparison.Ordinal));


			if (current is not null)
			{
				await SwapIconOnlyAsync(e.PluginId, current, snapshot).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			_logger.Error(exception, "Failed to apply a committed icon asset for plugin '{PluginId}'", e.PluginId);
		}
	}

	private async Task SwapIconOnlyAsync(string pluginId, IIntegration current, RemotePluginCapabilitySnapshot snapshot)
	{
		var adapter = RemotePluginIntegrationFactory.Create(pluginId,
			current.Name,
			current.Version,
			snapshot,
			_invoker,
			_connectionState,
			_assetCache,
			true,
			current is IConfigFlowProvider,
			current is IDynamicEventOptionsProvider);
		adapter.VariableSubscriptions = _variableSubscriptions;

		var registration = await _integrationRegistry.RegisterAsync(adapter,
				IntegrationOrigin.Plugin,
				OwnedBy(pluginId))
			.ConfigureAwait(false);

		if (registration.Registered)
		{
			await PublishStateChangedAsync(pluginId, CancellationToken.None).ConfigureAwait(false);
		}
	}

	public async Task RegisterInstalledButStoppedAsync(CancellationToken cancellationToken = default)
	{
		var connectedPluginIds = new HashSet<string>(_sessionRegistry.Snapshot().Select(session => session.PluginId),
			StringComparer.Ordinal);

		foreach (var installed in InstalledPlugins())
		{
			if (connectedPluginIds.Contains(installed.PluginId))
			{
				continue;
			}

			await RegisterDetachedAsync(installed).ConfigureAwait(false);
		}
	}

	public async Task RegisterInstalledDetachedAsync(
		string pluginId,
		CancellationToken cancellationToken = default)
	{
		if (_sessionRegistry.Snapshot()
			.Any(session =>
				string.Equals(session.PluginId, pluginId, StringComparison.Ordinal)))
		{
			return;
		}

		var installed = InstalledPlugins()
			.FirstOrDefault(candidate => string.Equals(candidate.PluginId, pluginId, StringComparison.Ordinal));

		if (installed is null)
		{
			return;
		}

		await RegisterDetachedAsync(installed).ConfigureAwait(false);
	}

	public async Task UnregisterVanishedInstallationsAsync(CancellationToken cancellationToken = default)
	{
		// Discover() lists one entry per plugin directory whether or not it holds versions, so a
		// half-removed install still counts as present and keeps its card - it is still uninstallable
		// from the page, which is how a user gets rid of it. Only an id whose directory is gone entirely
		// has vanished.
		var present = _installationCatalog.Discover()
			.Select(plugin => plugin.PluginId)
			.ToHashSet(StringComparer.Ordinal);
		var swept = new HashSet<string>(StringComparer.Ordinal);

		foreach (var integration in _integrationRegistry.Integrations.ToList())
		{
			cancellationToken.ThrowIfCancellationRequested();

			// An integration other than the implicit one is judged by the plugin that owns it.
			var pluginId = (integration as RemotePluginIntegration)?.OwnerPluginId ?? integration.Id;

			if (_integrationRegistry.GetOrigin(integration.Id) != IntegrationOrigin.Plugin
				|| present.Contains(pluginId)
				|| !swept.Add(pluginId))
			{
				continue;
			}

			// Read per candidate rather than once up front: this runs on a timer against a registry that
			// a connecting plugin writes to, and a session that arrives mid-sweep must keep the adapter
			// it just registered. A plugin with no installation and a session is a developer build.
			if (HasSession(pluginId))
			{
				continue;
			}

			await UnregisterForGoodAsync(pluginId, cancellationToken).ConfigureAwait(false);
			_logger.Warning("Unregistered integration '{PluginId}': its installation is no longer on disk",
				pluginId);
		}
	}

	private bool HasSession(string pluginId)
	{
		return _sessionRegistry.Snapshot()
			.Any(session => string.Equals(session.PluginId, pluginId, StringComparison.Ordinal));
	}

	private bool HasSessionOtherThan(string pluginId, string sessionId)
	{
		return _sessionRegistry.Snapshot()
			.Any(session => string.Equals(session.PluginId, pluginId, StringComparison.Ordinal)
				&& !string.Equals(session.SessionId, sessionId, StringComparison.Ordinal));
	}

	private IEnumerable<InstalledPlugin> InstalledPlugins()
	{
		return _installationCatalog.Discover().Where(plugin => plugin.Versions.Count > 0);
	}

	private async Task<bool> RegisterDetachedAsync(InstalledPlugin installed)
	{
		var snapshot = _snapshotStore.GetSnapshot(installed.PluginId);
		var displayName = PluginDisplayNameResolver.Resolve(null,
			ManifestNameOf(installed),
			installed.PluginId);
		var version = PluginVersionResolver.Resolve(installed.ActiveVersion?.Version, null);

		var adapter = RemotePluginIntegrationFactory.Create(installed.PluginId,
			displayName,
			version,
			snapshot,
			_invoker,
			_connectionState,
			_assetCache,
			string.Equals(snapshot.IconContentHash, snapshot.IconBytesContentHash, StringComparison.Ordinal)
			&& snapshot.IconBytes.Length > 0,
			snapshot.AcceptedKinds.Contains(CapabilityKinds.ConfigFlow),
			snapshot.HasDynamicEventOptions);
		adapter.VariableSubscriptions = _variableSubscriptions;

		var registration = await _integrationRegistry.RegisterAsync(adapter,
				IntegrationOrigin.Plugin,
				OwnedBy(installed.PluginId))
			.ConfigureAwait(false);

		if (!registration.Registered)
		{
			_logger.Warning("Could not register a detached adapter for installed plugin '{PluginId}': {Reason}",
				installed.PluginId,
				registration.Describe());
			return false;
		}

		await PublishCatalogChangedAsync(installed.PluginId, CancellationToken.None).ConfigureAwait(false);
		return true;
	}

	// Named explicitly so the registry checks the owning plugin, not the adapter id, before a replacement.
	private static IntegrationMetadata OwnedBy(string pluginId)
	{
		return IntegrationMetadata.Default with { OwnerPluginId = pluginId };
	}

	public void Dispose()
	{
		_sessionRegistry.SessionEnded -= OnSessionEnded;
		_assetReceiver.AssetCommitted -= OnAssetCommitted;
	}

	private void OnSessionEnded(object? sender, PluginSessionEndedEventArgs e)
	{
		// Detached (resumable) is deliberately not handled here - the adapter stays registered and
		// degrades live via IRemotePluginConnectionState. Only Pruned (the resume window elapsed, or an
		// explicit terminate) is a truly gone session.
		if (e.Reason != PluginSessionEndReason.Pruned)
		{
			return;
		}

		_undeclaredVariablesSessions.TryRemove(new KeyValuePair<string, string>(e.PluginId, e.SessionId));

		_notificationManager?.CloseOwner(e.PluginId);

		// PluginSessionRegistry.Create raises this same event for the record a new session replaces, and
		// by the time it does, the new session is already registered under this plugin id. Keying on
		// PluginId alone would let the replaced record's own prune - arriving after the new session took
		// over - unregister the *new* session's adapter, racing its RegisterAsync with nothing left to
		// re-add it. Only unregister when the plugin id genuinely has no live session, or still points at
		// the very session that just ended.
		var current = _sessionRegistry.Snapshot()
			.FirstOrDefault(session => string.Equals(session.PluginId, e.PluginId, StringComparison.Ordinal));
		if (current is not null && !string.Equals(current.SessionId, e.SessionId, StringComparison.Ordinal))
		{
			return;
		}

		_ = UnregisterPrunedAsync(e.PluginId, e.SessionId);
	}

	private async Task UnregisterPrunedAsync(string pluginId, string endedSessionId)
	{
		try
		{
			if (HasSessionOtherThan(pluginId, endedSessionId))
			{
				return;
			}

			var installed = InstalledPlugins()
				.FirstOrDefault(candidate => string.Equals(candidate.PluginId, pluginId, StringComparison.Ordinal));
			if (installed is null)
			{
				await UnregisterForGoodAsync(pluginId, CancellationToken.None).ConfigureAwait(false);
				return;
			}

			// Only the implicit integration comes back detached: the others are announced as gone.
			var others = OtherIntegrationIdsOf(pluginId);
			await UnregisterAsync(pluginId).ConfigureAwait(false);
			if (!await RegisterDetachedAsync(installed).ConfigureAwait(false))
			{
				await PublishCatalogChangedAsync(pluginId, CancellationToken.None).ConfigureAwait(false);
			}

			foreach (var integrationId in others)
			{
				await PublishCatalogChangedAsync(integrationId, CancellationToken.None).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			_logger.Error(exception,
				"Failed to unregister plugin '{PluginId}' after its session was pruned",
				pluginId);
		}
	}

	private static List<CapabilityIdConflict> Validate(
		string pluginId,
		IReadOnlyList<DeclaredCapability> declaredCapabilities,
		IReadOnlyCollection<string> acceptedKinds)
	{
		var conflicts = new List<CapabilityIdConflict>();

		var ownerConflict = DeclaredIdValidator.ValidateOwner(pluginId, OwnerIdKind.Package, "Plugin");
		if (ownerConflict is not null)
		{
			conflicts.Add(ownerConflict);
			return conflicts;
		}

		ValidateDeclarations(conflicts, pluginId, declaredCapabilities, acceptedKinds);
		return conflicts;
	}

	private static void ValidateDeclarations(
		List<CapabilityIdConflict> conflicts,
		string ownerId,
		IReadOnlyList<DeclaredCapability> declaredCapabilities,
		IReadOnlyCollection<string> acceptedKinds)
	{
		var byKind = declaredCapabilities
			.Where(capability => acceptedKinds.Contains(capability.Kind))
			.GroupBy(capability => capability.Kind, StringComparer.Ordinal);

		foreach (var group in byKind)
		{
			var localIds = group.Select(capability => capability.LocalId).ToList();

			if (_perItemKinds.Contains(group.Key))
			{
				DeclaredIdValidator.Validate(conflicts, ownerId, CapabilityTypeName(group.Key), localIds);
				continue;
			}

			if (localIds.Count != 1)
			{
				conflicts.Add(new CapabilityIdConflict(ownerId,
					CapabilityTypeName(group.Key),
					string.Join(", ", localIds),
					$"The '{group.Key}' capability must declare exactly one local id, found {localIds.Count}."));
				continue;
			}

			DeclaredIdValidator.Validate(conflicts, ownerId, CapabilityTypeName(group.Key), localIds);
		}
	}

	private static string CapabilityTypeName(string kind)
	{
		return kind.Length == 0 ? kind : char.ToUpperInvariant(kind[0]) + kind[1..];
	}

	private async Task RejectAsync(
		string pluginId,
		string displayName,
		IntegrationRegistrationResult registration,
		CancellationToken cancellationToken)
	{
		IntegrationRegistrationRejectionNotifier.Raise(_userNotificationStore, pluginId, displayName, registration);

		var error = new ProtocolError
		{
			Code = ProtocolErrorCodes.InvalidPayload,
			Message = registration.Describe() is { Length: > 0 } describe
				? describe
				: "The host rejected this plugin's declared capabilities.",
			Retryable = false
		};

		await _sessionRegistry.SendToPlugin(pluginId,
				new ProtocolEnvelope
				{
					Type = MessageTypes.ProtocolError,
					Id = Guid.CreateVersion7().ToString(),
					Error = error,
					Payload = JsonSerializer.SerializeToElement(error, PluginProtocolJson.Options)
				},
				cancellationToken)
			.ConfigureAwait(false);

		await _sessionRegistry.TerminateForPlugin(pluginId,
				ProtocolCloseCodes.RegistrationRejected,
				"Registration rejected.")
			.ConfigureAwait(false);
	}

	private async Task PublishStateChangedAsync(string pluginId, CancellationToken cancellationToken)
	{
		await using var scope = _serviceScopeFactory.CreateAsyncScope();
		var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
		await mediator.Publish(new IntegrationStateChangedNotification(pluginId), cancellationToken)
			.ConfigureAwait(false);
	}

	// Battery devices go only here, not in UnregisterAsync: that also runs on every capability re-declare
	// and session prune, where a session's devices are withdrawn by session instead.
	private async Task UnregisterForGoodAsync(string pluginId, CancellationToken cancellationToken)
	{
		_batteries?.RemoveAll(pluginId);
		var others = OtherIntegrationIdsOf(pluginId);
		await UnregisterAsync(pluginId, cancellationToken).ConfigureAwait(false);
		await PublishCatalogChangedAsync(pluginId, cancellationToken).ConfigureAwait(false);
		foreach (var integrationId in others)
		{
			await PublishCatalogChangedAsync(integrationId, cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task PublishCatalogChangedAsync(string pluginId, CancellationToken cancellationToken)
	{
		await using var scope = _serviceScopeFactory.CreateAsyncScope();
		var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
		await mediator.Publish(new IntegrationCatalogChangedNotification(pluginId), cancellationToken)
			.ConfigureAwait(false);
	}

	private string DisplayNameOf(string pluginId)
	{
		var session = SessionSnapshotFor(pluginId);

		if (session is not null)
		{
			return PluginDisplayNameResolver.Resolve(session, null, pluginId);
		}

		var installed = _installationCatalog.Discover()
			.FirstOrDefault(candidate => string.Equals(candidate.PluginId, pluginId, StringComparison.Ordinal));

		return PluginDisplayNameResolver.Resolve(null,
			installed is not null ? ManifestNameOf(installed) : null,
			pluginId);
	}

	private string ResolveVersion(string pluginId)
	{
		var installedVersion = _installationCatalog.TryResolveActive(pluginId, out var version)
			? version?.Version
			: null;

		return PluginVersionResolver.Resolve(installedVersion, SessionSnapshotFor(pluginId)?.DeclaredVersion);
	}

	private PluginSessionSnapshot? SessionSnapshotFor(string pluginId)
	{
		return _sessionRegistry.Snapshot()
			.FirstOrDefault(session => string.Equals(session.PluginId, pluginId, StringComparison.Ordinal));
	}

	private string? ManifestNameOf(InstalledPlugin installed)
	{
		if (installed.ActiveVersion is not { } active)
		{
			return null;
		}

		var result = _manifestReader.Read(active.ManifestPath, installed.PluginId, active.Version);
		return result.Success ? result.Manifest!.Name : null;
	}
}
