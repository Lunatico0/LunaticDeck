using MacroDeck.Plugin.Packaging.Manifest;
using MacroDeck.Plugin.Protocol.Callbacks;
using MacroDeck.Plugin.Protocol.Handshake;
using MacroDeck.Sdk.Identity;
using MacroDeckHost.Application.Integrations;
using MacroDeckHost.Application.Persistence.Repositories;
using MacroDeckHost.Application.Plugins.Runtime;
using MacroDeckHost.Application.Plugins.Trust;

namespace MacroDeckHost.Application.Plugins;

/// <summary>What the host answered to a plugin's declared integrations: one result per declared id, in
/// order, and the accepted ones with the display name the plugin gave them.</summary>
public sealed record PluginIntegrationNegotiation
{
	public required IReadOnlyList<IntegrationNegotiationResult> Results { get; init; }

	public required IReadOnlyList<DeclaredIntegration> Accepted { get; init; }
}

public interface IPluginIntegrationNegotiator
{
	/// <summary>Decides which declared integrations the session may host. Returns <c>null</c> when the
	/// session does not hold <see cref="HostApiFeatures.MultipleIntegrations" /> or declared no list, so the
	/// session keeps its single implicit integration exactly as before.</summary>
	Task<PluginIntegrationNegotiation?> Negotiate(
		PluginSessionIdentity identity,
		IReadOnlyList<DeclaredIntegration>? declared,
		IReadOnlyList<string> sessionFeatures);
}

public sealed class PluginIntegrationNegotiator : IPluginIntegrationNegotiator
{
	/// <summary>Every first-party plugin id starts with this prefix, dot included, so a plugin named
	/// <c>io.github.lunatico0.lunaticdeckx</c> is not first party. A reserved legacy id (<c>app.macro-deck.*</c>)
	/// is owned by no plugin id, so only a trusted, host-launched first-party plugin may claim one.</summary>
	public const string FirstPartyPluginIdPrefix = "io.github.lunatico0.lunaticdeck.";

	private readonly IIntegrationRegistry _integrations;
	private readonly IPluginTrustRecordRepository _trustRecords;
	private readonly IPluginInstallationCatalog _installationCatalog;
	private readonly IPluginManifestReader _manifestReader;

	public PluginIntegrationNegotiator(
		IIntegrationRegistry integrations,
		IPluginTrustRecordRepository trustRecords,
		IPluginInstallationCatalog installationCatalog,
		IPluginManifestReader manifestReader)
	{
		_integrations = integrations;
		_trustRecords = trustRecords;
		_installationCatalog = installationCatalog;
		_manifestReader = manifestReader;
	}

	public async Task<PluginIntegrationNegotiation?> Negotiate(
		PluginSessionIdentity identity,
		IReadOnlyList<DeclaredIntegration>? declared,
		IReadOnlyList<string> sessionFeatures)
	{
		if (declared is null || !sessionFeatures.Contains(HostApiFeatures.MultipleIntegrations, StringComparer.Ordinal))
		{
			return null;
		}

		var installed = new InstalledFacts(this, identity.PluginId);
		var seen = new HashSet<string>(StringComparer.Ordinal);
		var results = new List<IntegrationNegotiationResult>(declared.Count);
		var accepted = new List<DeclaredIntegration>();

		foreach (var integration in declared)
		{
			// A null entry carries no id to answer for, so it gets no result.
			if (integration?.Id is not { } id)
			{
				continue;
			}

			var rejection = seen.Add(id)
				? await Admit(identity, id, installed) ?? ConflictWithBuiltIn(id) ?? MissingFromManifest(identity, id, installed)
				: IntegrationNegotiationReasons.Duplicate;

			if (rejection is null)
			{
				results.Add(IntegrationNegotiationResult.Accept(id));
				accepted.Add(integration);
			}
			else
			{
				results.Add(IntegrationNegotiationResult.Reject(id, rejection));
			}
		}

		return new PluginIntegrationNegotiation { Results = results, Accepted = accepted };
	}

	// Null admits the id; otherwise the reason it is refused. The implicit id and the plugin's own children
	// are owned outright. A reserved legacy id is owned by no plugin id, so every condition must hold, and the
	// first one that fails names the rejection.
	private static async Task<string?> Admit(PluginSessionIdentity identity, string id, InstalledFacts installed)
	{
		var pluginId = identity.PluginId;

		if (string.Equals(id, pluginId, StringComparison.Ordinal) || MacroDeckId.IsOwnedBy(id, pluginId))
		{
			return null;
		}

		if (!MacroDeckId.IsReservedLegacyId(id))
		{
			return IntegrationNegotiationReasons.IdNotAllowed;
		}

		if (await installed.ActiveVerdict() != PluginTrustVerdict.Trusted)
		{
			return IntegrationNegotiationReasons.NotTrusted;
		}

		if (!pluginId.StartsWith(FirstPartyPluginIdPrefix, StringComparison.Ordinal))
		{
			return IntegrationNegotiationReasons.IdNotAllowed;
		}

		return identity.Origin == PluginSessionOrigin.Managed ? null : IntegrationNegotiationReasons.DevelopmentPlugin;
	}

	// A built-in keeps its id. A registration with plugin origin (this plugin's adapter from a session being
	// replaced) is not a conflict: the registrar replaces it.
	private string? ConflictWithBuiltIn(string id)
	{
		return _integrations.TryGetOrigin(id, out var origin) && origin == IntegrationOrigin.BuiltIn
			? IntegrationNegotiationReasons.ConflictsWithBuiltIn
			: null;
	}

	// Only an installed manifest that lists its integrations is enforced, and never for the implicit id.
	private static string? MissingFromManifest(PluginSessionIdentity identity, string id, InstalledFacts installed)
	{
		if (string.Equals(id, identity.PluginId, StringComparison.Ordinal)
			|| installed.ManifestIntegrationIds() is not { } listed)
		{
			return null;
		}

		return listed.Contains(id) ? null : IntegrationNegotiationReasons.NotInManifest;
	}

	// Read at most once per negotiation, and only when a declared id needs them.
	private sealed class InstalledFacts(PluginIntegrationNegotiator owner, string pluginId)
	{
		private bool _activeResolved;
		private InstalledPluginVersion? _active;
		private bool _verdictRead;
		private PluginTrustVerdict? _verdict;
		private bool _manifestRead;
		private HashSet<string>? _manifestIntegrationIds;

		// The verdict of the version that runs, not the best any version ever had: an older trusted install
		// must not vouch for an unsigned update.
		public async Task<PluginTrustVerdict?> ActiveVerdict()
		{
			if (!_verdictRead)
			{
				_verdictRead = true;
				if (Active() is { } active)
				{
					var record = await owner._trustRecords.GetVersion(pluginId, active.Version);
					_verdict = PluginTrustRecordVerdicts.Parse(record?.AdmittedVerdict);
				}
			}

			return _verdict;
		}

		public HashSet<string>? ManifestIntegrationIds()
		{
			if (!_manifestRead)
			{
				_manifestRead = true;
				if (Active() is { } active)
				{
					var result = owner._manifestReader.Read(active.ManifestPath, pluginId, active.Version);
					if (result is { Success: true, Manifest.Integrations: { } integrations })
					{
						_manifestIntegrationIds = new HashSet<string>(
							integrations.Select(integration => integration.Id),
							StringComparer.Ordinal);
					}
				}
			}

			return _manifestIntegrationIds;
		}

		private InstalledPluginVersion? Active()
		{
			if (!_activeResolved)
			{
				_activeResolved = true;
				owner._installationCatalog.TryResolveActive(pluginId, out _active);
			}

			return _active;
		}
	}
}
