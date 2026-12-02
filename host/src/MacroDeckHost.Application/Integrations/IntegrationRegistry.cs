using System.Collections.Concurrent;
using System.Reflection;
using MacroDeckHost.Application.Persistence;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.Identity;
using Microsoft.Extensions.DependencyInjection;
using ILogger = Serilog.ILogger;

namespace MacroDeckHost.Application.Integrations;

public class IntegrationRegistry : IIntegrationRegistry
{
	// One immutable entry per id, so a reader never sees the integration of one registration next to the
	// origin, metadata or owner of another. Writers take _registrationGate so a check-then-replace is atomic.
	private readonly ConcurrentDictionary<string, Registration> _registrations = new();
	private readonly Lock _registrationGate = new();
	private readonly ConcurrentDictionary<string, bool> _enabledState;
	private readonly ConcurrentDictionary<string, long> _disabledVersions = new();
	private long _nextRegistration;
	private readonly IServiceScopeFactory _serviceScopeFactory;
	private readonly IIntegrationStateStore _stateStore;
	private readonly ILogger _logger;

	public IntegrationRegistry(
		IServiceScopeFactory serviceScopeFactory,
		IIntegrationStateStore stateStore,
		ILogger logger)
	{
		_serviceScopeFactory = serviceScopeFactory;
		_stateStore = stateStore;
		_logger = logger;
		_enabledState = new ConcurrentDictionary<string, bool>(stateStore.Load());
	}

	public event EventHandler<IntegrationAvailabilityChangedEventArgs>? AvailabilityChanged;

	public IReadOnlyList<IIntegration> Integrations =>
		_registrations.Values
			.OrderBy(registration => registration.Order)
			.Select(registration => registration.Integration)
			.ToList()
			.AsReadOnly();

	public IActionDefinition? FindAction(string integrationId, string actionId)
	{
		if (!_registrations.TryGetValue(integrationId, out var registration))
		{
			return null;
		}

		return registration.Integration.Actions.FirstOrDefault(a => a.Id == actionId && a.RunsHere());
	}

	public IActionDefinition? FindAction(QualifiedId id)
	{
		return FindAction(id.OwnerId, id.LocalId);
	}

	public IReadOnlyList<ActionDescriptor> GetActions(bool enabledOnly = true)
	{
		var descriptors = new List<ActionDescriptor>();

		foreach (var integration in _registrations.Values.Select(registration => registration.Integration))
		{
			if (enabledOnly && !IsEnabled(integration.Id))
			{
				continue;
			}

			foreach (var action in integration.Actions)
			{
				if (!action.RunsHere())
				{
					continue;
				}

				if (QualifiedId.TryCreate(integration.Id,
					action.Id,
					OwnerIdKind.Package,
					LocalIdKind.Declared,
					out var id))
				{
					descriptors.Add(new ActionDescriptor(id, integration, action));
				}
			}
		}

		return descriptors;
	}

	public bool IsEnabled(string integrationId)
	{
		_registrations.TryGetValue(integrationId, out var registration);
		if (registration?.Integration is ISystemIntegration system)
		{
			return system.IsActive;
		}

		if (_enabledState.TryGetValue(integrationId, out var enabled))
		{
			return enabled;
		}

		if (registration is null)
		{
			return true;
		}

		return registration.Metadata.EnabledByDefault && !registration.Integration.RequiresConfiguration();
	}

	public IntegrationOrigin GetOrigin(string integrationId)
	{
		return _registrations.TryGetValue(integrationId, out var registration)
			? registration.Origin
			: IntegrationOrigin.BuiltIn;
	}

	public bool TryGetOrigin(string integrationId, out IntegrationOrigin origin)
	{
		if (_registrations.TryGetValue(integrationId, out var registration))
		{
			origin = registration.Origin;
			return true;
		}

		origin = default;
		return false;
	}

	public void SetEnabled(string integrationId, bool enabled)
	{
		if (_registrations.TryGetValue(integrationId, out var registration)
			&& registration.Integration is ISystemIntegration)
		{
			return;
		}

		_enabledState[integrationId] = enabled;
		if (!enabled)
		{
			_disabledVersions.AddOrUpdate(integrationId, 1, (_, version) => version + 1);
		}

		_stateStore.Save(_enabledState);

		_logger.Information("Integration '{IntegrationId}' {State}",
			integrationId,
			enabled ? "enabled" : "disabled");

		AvailabilityChanged?.Invoke(this,
			new IntegrationAvailabilityChangedEventArgs { IntegrationId = integrationId, IsAvailable = enabled });
	}

	public bool IsExplicitlyDisabled(string integrationId)
	{
		return _enabledState.TryGetValue(integrationId, out var enabled) && !enabled;
	}

	public long DisabledVersion(string integrationId)
	{
		return _disabledVersions.GetValueOrDefault(integrationId);
	}

	// Both clears are compare-and-remove, so a choice a concurrent SetEnabled has just stored survives.
	public bool ClearDisabledChoice(string integrationId)
	{
		if (!ClearChoice(integrationId, false))
		{
			return false;
		}

		// The user's off choice no longer blocks the integration, so consumers waiting for it may resume.
		AvailabilityChanged?.Invoke(this,
			new IntegrationAvailabilityChangedEventArgs { IntegrationId = integrationId, IsAvailable = true });
		return true;
	}

	public void ClearEnabledChoice(string integrationId)
	{
		ClearChoice(integrationId, true);
	}

	private bool ClearChoice(string integrationId, bool storedChoice)
	{
		if (!_enabledState.TryRemove(new KeyValuePair<string, bool>(integrationId, storedChoice)))
		{
			return false;
		}

		_stateStore.Save(_enabledState);
		_logger.Information("Integration '{IntegrationId}' no longer has a stored choice", integrationId);
		return true;
	}

	public Task<IntegrationRegistrationResult> RegisterAsync(
		IIntegration integration,
		IntegrationOrigin origin = IntegrationOrigin.BuiltIn,
		IntegrationMetadata? metadata = null)
	{
		var conflicts = IntegrationCapabilityValidator.Validate(integration);
		if (conflicts.Count > 0)
		{
			var result = IntegrationRegistrationResult.Invalid(conflicts);
			_logger.Error("Rejecting integration '{IntegrationId}' ({IntegrationType}): {Conflicts}",
				integration.Id,
				integration.GetType().FullName,
				result.Describe());
			return Task.FromResult(result);
		}

		var resolvedMetadata = metadata ?? MetadataFromAttribute(integration);
		// A remote plugin adapter that names no owner is owned by the plugin whose id it carries.
		var owner = origin == IntegrationOrigin.Plugin ? resolvedMetadata.OwnerPluginId ?? integration.Id : null;

		Registration? existing;
		var replaced = false;
		lock (_registrationGate)
		{
			if (_registrations.TryGetValue(integration.Id, out existing))
			{
				// A remote plugin reconnecting (inside the resume window, or an installed-but-stopped plugin
				// that then connects) re-registers under the same id its own prior adapter still holds - that
				// is a replacement, not a genuine collision, and must not be rejected: RegistrationRejected is
				// terminal (see ProtocolCloseCodes), so refusing it here would make reconnection impossible.
				// Only the same owner may replace: a built-in integration, or an integration another plugin
				// owns, is a real collision and stays rejected below. Enabled state deliberately survives: it
				// lives in _enabledState, which this branch never touches, same as UnregisterAsync's own
				// guarantee. The registration order survives too, so the replacement keeps its place.
				if (origin == IntegrationOrigin.Plugin
					&& existing.Origin == IntegrationOrigin.Plugin
					&& string.Equals(existing.Owner, owner, StringComparison.Ordinal))
				{
					_registrations[integration.Id] = existing with
					{
						Integration = integration, Metadata = resolvedMetadata
					};
					replaced = true;
				}
			}
			else
			{
				_registrations[integration.Id] = new Registration(integration,
					origin,
					resolvedMetadata,
					owner,
					++_nextRegistration);
			}
		}

		if (existing is not null && !replaced)
		{
			_logger.Error(
				"Rejecting integration '{IntegrationId}' ({IntegrationType}): that id is already registered by "
				+ "'{RegisteredType}'. Integration ids must be globally unique.",
				integration.Id,
				integration.GetType().FullName,
				existing.Integration.GetType().FullName);
			return Task.FromResult(IntegrationRegistrationResult.DuplicateOwner);
		}

		_logger.Information("{Action} integration '{IntegrationId}' ({IntegrationName} v{IntegrationVersion})",
			replaced ? "Replacing" : "Registering",
			integration.Id,
			// A LocalizedText would be destructured into its parts by Serilog; a log line wants the
			// diagnostic rendering instead.
			integration.Name.ToString(),
			integration.Version);

		return Task.FromResult(IntegrationRegistrationResult.Success);
	}

	public Task<bool> UnregisterAsync(string integrationId)
	{
		bool removed;
		lock (_registrationGate)
		{
			removed = _registrations.TryRemove(integrationId, out _);
		}

		if (removed)
		{
			_logger.Information("Unregistering integration '{IntegrationId}'", integrationId);

			AvailabilityChanged?.Invoke(this,
				new IntegrationAvailabilityChangedEventArgs { IntegrationId = integrationId, IsAvailable = false });
		}
		else
		{
			_logger.Warning("Cannot unregister integration '{IntegrationId}': it was not registered", integrationId);
		}

		return Task.FromResult(removed);
	}

	private static IntegrationMetadata MetadataFromAttribute(IIntegration integration)
	{
		var attribute = integration.GetType().GetCustomAttribute<MacroDeckIntegrationAttribute>();
		if (attribute is null)
		{
			return IntegrationMetadata.Default;
		}

		return new IntegrationMetadata
		{
			Platforms = attribute.Platforms,
			EnabledByDefault = attribute.EnabledByDefault
		};
	}

	private sealed record Registration(
		IIntegration Integration,
		IntegrationOrigin Origin,
		IntegrationMetadata Metadata,
		string? Owner,
		long Order);
}
