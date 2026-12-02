using MacroDeck.Plugin.Packaging.Manifest;
using MacroDeck.Plugin.Protocol.Callbacks;
using MacroDeck.Plugin.Protocol.Handshake;
using MacroDeckHost.Application.Integrations;
using MacroDeckHost.Application.Plugins;
using MacroDeckHost.Application.Plugins.Runtime;
using MacroDeckHost.Application.Plugins.Trust;
using MacroDeckHost.Tests.UnitTests.Integrations;
using MacroDeckHost.Tests.UnitTests.Plugins.Installation;
using Microsoft.Extensions.DependencyInjection;

namespace MacroDeckHost.Tests.UnitTests.Plugins;

[TestFixture]
public class PluginIntegrationNegotiatorTests
{
	private const string PluginId = "com.example.app";
	private const string FirstPartyPluginId = "io.github.lunatico0.lunaticdeck.obs-bridge";
	private const string LegacyId = "app.macro-deck.obs";

	private static readonly string[] _multiple = [HostApiFeatures.MultipleIntegrations];

	private IntegrationRegistry _integrations = null!;
	private InMemoryPluginTrustRecordRepository _trust = null!;
	private FakePluginInstallationCatalog _catalog = null!;
	private FakePluginManifestReader _manifests = null!;
	private PluginIntegrationNegotiator _negotiator = null!;

	[SetUp]
	public void SetUp()
	{
		_integrations = new IntegrationRegistry(
			new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
			new IntegrationLifecycleTests.FakeIntegrationStateStore(),
			Serilog.Core.Logger.None);
		_trust = new InMemoryPluginTrustRecordRepository();
		_catalog = new FakePluginInstallationCatalog();
		_manifests = new FakePluginManifestReader();
		_negotiator = new PluginIntegrationNegotiator(_integrations, _trust, _catalog, _manifests);
	}

	[Test]
	public async Task Without_the_feature_or_without_a_list_nothing_is_negotiated()
	{
		var withoutFeature = await _negotiator.Negotiate(Identity(), [Declared(PluginId)], []);
		var withoutList = await _negotiator.Negotiate(Identity(), null, _multiple);

		Assert.Multiple(() =>
		{
			Assert.That(withoutFeature, Is.Null);
			Assert.That(withoutList, Is.Null);
		});
	}

	[Test]
	public async Task The_implicit_integration_is_accepted()
	{
		var result = await Negotiate(Identity(), Declared(PluginId, "Example"));

		Assert.Multiple(() =>
		{
			Assert.That(result.Results, Is.EqualTo(new[] { IntegrationNegotiationResult.Accept(PluginId) }));
			Assert.That(result.Accepted, Is.EqualTo(new[] { Declared(PluginId, "Example") }));
		});
	}

	[Test]
	public async Task Two_children_of_the_plugin_id_are_accepted()
	{
		var result = await Negotiate(Identity(),
			Declared("com.example.app.audio", "Audio"),
			Declared("com.example.app.lights"));

		Assert.Multiple(() =>
		{
			Assert.That(result.Results.All(r => r.Accepted), Is.True);
			Assert.That(result.Accepted,
				Is.EqualTo(new[] { Declared("com.example.app.audio", "Audio"), Declared("com.example.app.lights") }));
		});
	}

	[Test]
	public async Task A_foreign_id_is_not_allowed()
	{
		var result = await Negotiate(Identity(), Declared("com.other.thing"));

		AssertRejected(result, "com.other.thing", IntegrationNegotiationReasons.IdNotAllowed);
	}

	[Test]
	public async Task A_plain_string_prefix_is_not_ownership()
	{
		var result = await Negotiate(Identity("com.a.b"), Declared("com.a.bc"));

		AssertRejected(result, "com.a.bc", IntegrationNegotiationReasons.IdNotAllowed);
	}

	[Test]
	public async Task Only_the_repeated_id_is_rejected_as_duplicate()
	{
		var result = await Negotiate(Identity(),
			Declared("com.example.app.audio", "First"),
			Declared("com.example.app.audio", "Second"));

		Assert.Multiple(() =>
		{
			Assert.That(result.Results,
				Is.EqualTo(new[]
				{
					IntegrationNegotiationResult.Accept("com.example.app.audio"),
					IntegrationNegotiationResult.Reject("com.example.app.audio",
						IntegrationNegotiationReasons.Duplicate)
				}));
			Assert.That(result.Accepted, Is.EqualTo(new[] { Declared("com.example.app.audio", "First") }));
		});
	}

	[Test]
	public async Task A_legacy_id_is_accepted_for_a_trusted_managed_first_party_plugin_when_allowlisted()
	{
		await Install(FirstPartyPluginId, PluginTrustRecordVerdicts.Trusted);

		var result = await Negotiate(Identity(FirstPartyPluginId), Declared(LegacyId, "OBS"));

		Assert.Multiple(() =>
		{
			Assert.That(result.Results, Is.EqualTo(new[] { IntegrationNegotiationResult.Accept(LegacyId) }));
			Assert.That(result.Accepted, Is.EqualTo(new[] { Declared(LegacyId, "OBS") }));
		});
	}

	[Test]
	public async Task A_legacy_id_needs_a_trusted_installed_version()
	{
		await Install(FirstPartyPluginId, PluginTrustRecordVerdicts.Unsigned);

		var result = await Negotiate(Identity(FirstPartyPluginId), Declared(LegacyId));

		AssertRejected(result, LegacyId, IntegrationNegotiationReasons.NotTrusted);
	}

	[Test]
	public async Task A_legacy_id_is_judged_by_the_active_version_not_an_older_trusted_one()
	{
		await _trust.Upsert(FirstPartyPluginId, "0.9.0", PluginTrustRecordVerdicts.Trusted, null, null, DateTime.UtcNow);
		await Install(FirstPartyPluginId, PluginTrustRecordVerdicts.Unsigned);

		var result = await Negotiate(Identity(FirstPartyPluginId), Declared(LegacyId));

		AssertRejected(result, LegacyId, IntegrationNegotiationReasons.NotTrusted);
	}

	[Test]
	public async Task A_legacy_id_needs_a_first_party_plugin_id()
	{
		await Install(PluginId, PluginTrustRecordVerdicts.Trusted);

		var result = await Negotiate(Identity(), Declared(LegacyId));

		AssertRejected(result, LegacyId, IntegrationNegotiationReasons.IdNotAllowed);
	}

	[Test]
	public async Task A_trusted_managed_first_party_plugin_may_claim_any_legacy_id_no_built_in_holds()
	{
		await Install(FirstPartyPluginId, PluginTrustRecordVerdicts.Trusted);

		var result = await Negotiate(Identity(FirstPartyPluginId), Declared("app.macro-deck.not-built-in"));

		Assert.That(result.Results,
			Is.EqualTo(new[] { IntegrationNegotiationResult.Accept("app.macro-deck.not-built-in") }));
	}

	[Test]
	public async Task A_legacy_id_is_never_granted_to_a_self_registered_plugin()
	{
		await Install(FirstPartyPluginId, PluginTrustRecordVerdicts.Trusted);

		var result = await Negotiate(Identity(FirstPartyPluginId, PluginSessionOrigin.SelfRegistered),
			Declared(LegacyId));

		AssertRejected(result, LegacyId, IntegrationNegotiationReasons.DevelopmentPlugin);
	}

	[Test]
	public async Task A_built_in_integration_keeps_its_id_and_only_that_id_is_rejected()
	{
		await _integrations.RegisterAsync(new FakeIntegration { Id = "com.example.app.audio" });

		var result = await Negotiate(Identity(),
			Declared("com.example.app.audio"),
			Declared("com.example.app.lights"));

		Assert.Multiple(() =>
		{
			Assert.That(result.Results,
				Is.EqualTo(new[]
				{
					IntegrationNegotiationResult.Reject("com.example.app.audio",
						IntegrationNegotiationReasons.ConflictsWithBuiltIn),
					IntegrationNegotiationResult.Accept("com.example.app.lights")
				}));
			Assert.That(result.Accepted, Is.EqualTo(new[] { Declared("com.example.app.lights") }));
		});
	}

	[Test]
	public async Task A_built_in_legacy_integration_wins_over_a_first_party_plugin()
	{
		await Install(FirstPartyPluginId, PluginTrustRecordVerdicts.Trusted);
		await _integrations.RegisterAsync(new FakeIntegration { Id = LegacyId });

		var result = await Negotiate(Identity(FirstPartyPluginId), Declared(LegacyId));

		AssertRejected(result, LegacyId, IntegrationNegotiationReasons.ConflictsWithBuiltIn);
	}

	[Test]
	public async Task The_plugins_own_registered_integration_is_not_a_built_in_conflict()
	{
		await _integrations.RegisterAsync(new FakeIntegration { Id = "com.example.app.audio" },
			IntegrationOrigin.Plugin,
			IntegrationMetadata.Default with { OwnerPluginId = PluginId });

		var result = await Negotiate(Identity(), Declared("com.example.app.audio"));

		Assert.That(result.Results, Is.EqualTo(new[] { IntegrationNegotiationResult.Accept("com.example.app.audio") }));
	}

	[Test]
	public async Task An_id_missing_from_the_installed_manifest_list_is_rejected_but_the_implicit_one_is_not()
	{
		await Install(PluginId, PluginTrustRecordVerdicts.Unsigned, ["com.example.app.audio"]);

		var result = await Negotiate(Identity(),
			Declared(PluginId),
			Declared("com.example.app.audio"),
			Declared("com.example.app.lights"));

		Assert.That(result.Results,
			Is.EqualTo(new[]
			{
				IntegrationNegotiationResult.Accept(PluginId),
				IntegrationNegotiationResult.Accept("com.example.app.audio"),
				IntegrationNegotiationResult.Reject("com.example.app.lights",
					IntegrationNegotiationReasons.NotInManifest)
			}));
	}

	[Test]
	public async Task A_manifest_without_a_list_requires_nothing()
	{
		await Install(PluginId, PluginTrustRecordVerdicts.Unsigned);

		var result = await Negotiate(Identity(),
			Declared("com.example.app.audio"),
			Declared("com.example.app.lights"));

		Assert.That(result.Results.All(r => r.Accepted), Is.True);
	}

	private async Task<PluginIntegrationNegotiation> Negotiate(
		PluginSessionIdentity identity,
		params DeclaredIntegration[] declared)
	{
		var result = await _negotiator.Negotiate(identity, declared, _multiple);
		Assert.That(result, Is.Not.Null);
		return result!;
	}

	private static void AssertRejected(PluginIntegrationNegotiation result, string id, string reason)
	{
		Assert.Multiple(() =>
		{
			Assert.That(result.Results, Is.EqualTo(new[] { IntegrationNegotiationResult.Reject(id, reason) }));
			Assert.That(result.Accepted, Is.Empty);
		});
	}

	private async Task Install(string pluginId, string verdict, IReadOnlyList<string>? manifestIntegrations = null)
	{
		const string version = "1.0.0";
		var manifestPath = $"/plugins/{pluginId}/{version}/manifest.json";

		_catalog.Plugins.Add(new InstalledPlugin
		{
			PluginId = pluginId,
			PluginDirectory = $"/plugins/{pluginId}",
			Versions = [],
			ActiveVersion = new InstalledPluginVersion
			{
				Version = version, VersionDirectory = $"/plugins/{pluginId}/{version}", ManifestPath = manifestPath
			}
		});

		_manifests.ResultsByPath[manifestPath] = PluginManifestReadResult.Ok(new PluginManifest
		{
			ManifestVersion = 1,
			Id = pluginId,
			Name = "Example",
			Version = version,
			Entrypoints = new Dictionary<string, PluginEntrypoint>(),
			Integrations = manifestIntegrations?.Select(id => new PluginManifestIntegration { Id = id }).ToList()
		});

		await _trust.Upsert(pluginId, version, verdict, null, null, DateTime.UtcNow);
	}

	private static PluginSessionIdentity Identity(
		string pluginId = PluginId,
		PluginSessionOrigin origin = PluginSessionOrigin.Managed)
	{
		return new PluginSessionIdentity { PluginId = pluginId, DisplayName = "Example", Origin = origin };
	}

	private static DeclaredIntegration Declared(string id, string? displayName = null)
	{
		return new DeclaredIntegration { Id = id, DisplayName = displayName };
	}
}
