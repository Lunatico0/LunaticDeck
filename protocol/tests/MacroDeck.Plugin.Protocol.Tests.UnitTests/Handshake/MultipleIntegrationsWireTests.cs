using System.Text.Json;
using MacroDeck.Plugin.Protocol.Callbacks;
using MacroDeck.Plugin.Protocol.Capabilities;
using MacroDeck.Plugin.Protocol.Handshake;
using MacroDeck.Plugin.Protocol.Limits;
using MacroDeck.Plugin.Protocol.Serialization;
using MacroDeck.Plugin.Protocol.Versioning;

namespace MacroDeck.Plugin.Protocol.Tests.UnitTests.Handshake;

/// <summary>
/// Guards the optional fields that let one plugin own several integrations. The golden tests pin the
/// exact JSON each message produced before those fields existed, captured from the unchanged contracts:
/// a peer that does not use the new fields must keep writing byte-for-byte the same payloads, so an older
/// peer on the other end sees nothing new.
/// </summary>
[TestFixture]
public class MultipleIntegrationsWireTests
{
	private const string SampleSessionId = "0f8fad5b-d9cb-7f5b-9165-70867728950e";

	private static readonly string[] _frozenReasons =
	[
		"accepted", "id_not_allowed", "conflicts_with_built_in", "duplicate", "not_trusted", "development_plugin",
		"not_in_manifest"
	];

	[Test]
	public void Golden_capability_invoke_payload_without_new_fields_is_unchanged()
	{
		var bare = new CapabilityInvokePayload { Kind = "actions", LocalId = "set-volume", Operation = "execute" };
		var withArguments = bare with { Arguments = JsonDocument.Parse("""{"level":3}""").RootElement };

		Assert.Multiple(() =>
		{
			Assert.That(Serialize(bare),
				Is.EqualTo("""{"kind":"actions","localId":"set-volume","operation":"execute"}"""));
			Assert.That(Serialize(withArguments),
				Is.EqualTo(
					"""{"kind":"actions","localId":"set-volume","operation":"execute","arguments":{"level":3}}"""));
		});
	}

	[Test]
	public void Golden_declared_capability_without_new_fields_is_unchanged()
	{
		var bare = new DeclaredCapability
		{
			Kind = "actions",
			LocalId = "set-volume",
			VersionRange = new CapabilityVersionRange { Minimum = 1, Maximum = 2 }
		};
		var named = bare with { DisplayName = "Set volume" };

		Assert.Multiple(() =>
		{
			Assert.That(Serialize(bare),
				Is.EqualTo("""{"kind":"actions","localId":"set-volume","versionRange":{"minimum":1,"maximum":2}}"""));
			Assert.That(Serialize(named),
				Is.EqualTo(
					"""{"kind":"actions","localId":"set-volume","versionRange":{"minimum":1,"maximum":2},"displayName":"Set volume"}"""));
		});
	}

	[Test]
	public void Golden_host_invoke_payload_without_new_fields_is_unchanged()
	{
		var bare = new HostInvokePayload { Api = "variables", Operation = "get" };
		var withArguments = bare with { Arguments = JsonDocument.Parse("""{"name":"x"}""").RootElement };

		Assert.Multiple(() =>
		{
			Assert.That(Serialize(bare), Is.EqualTo("""{"api":"variables","operation":"get"}"""));
			Assert.That(Serialize(withArguments),
				Is.EqualTo("""{"api":"variables","operation":"get","arguments":{"name":"x"}}"""));
		});
	}

	[Test]
	public void Golden_plugin_session_request_without_new_fields_is_unchanged()
	{
		var bare = SampleRequest();
		var full = bare with
		{
			DeclaredVersion = "1.2.3",
			DeclaredName = "Example",
			Sdk = new PluginSdkUsage { SdkVersion = "1.0.0", DeprecatedApis = ["M:A.B"], Truncated = false },
			HostApiFeatures = ["scripts.input-color"]
		};

		Assert.Multiple(() =>
		{
			Assert.That(Serialize(bare),
				Is.EqualTo(
					"""{"requestedVersion":{"minimum":1,"maximum":1},"capabilities":[{"kind":"actions","localId":"set-volume","versionRange":{"minimum":1,"maximum":1}}]}"""));
			Assert.That(Serialize(full),
				Is.EqualTo(
					"""{"requestedVersion":{"minimum":1,"maximum":1},"capabilities":[{"kind":"actions","localId":"set-volume","versionRange":{"minimum":1,"maximum":1}}],"declaredVersion":"1.2.3","declaredName":"Example","sdk":{"sdkVersion":"1.0.0","deprecatedApis":["M:A.B"],"truncated":false},"hostApiFeatures":["scripts.input-color"]}"""));
		});
	}

	[Test]
	public void Golden_plugin_session_response_without_new_fields_is_unchanged()
	{
		var response = SampleResponse();

		// Limits and timeouts are spliced in from their own serialization so this test pins the response's
		// own fields, not the current value of every protocol limit.
		var expected =
			"""{"sessionId":"0f8fad5b-d9cb-7f5b-9165-70867728950e","sessionToken":"opaque-token","negotiatedVersion":1,"capabilities":[{"kind":"actions","accepted":true,"negotiatedVersion":1},{"kind":"weather","accepted":false,"rejectionReason":"unsupported"}],"limits":"""
			+ Serialize(response.Limits)
			+ ""","timeouts":"""
			+ Serialize(response.Timeouts)
			+ "}";

		Assert.That(Serialize(response), Is.EqualTo(expected));
	}

	[Test]
	public void Capability_invoke_payload_round_trips_an_integration_id()
	{
		var payload = new CapabilityInvokePayload
		{
			Kind = "actions", LocalId = "set-volume", Operation = "execute", IntegrationId = "com.example.app.audio"
		};

		var json = Serialize(payload);
		var actual = JsonSerializer.Deserialize<CapabilityInvokePayload>(json, PluginProtocolJson.Options);
		var fromOlderPeer = JsonSerializer.Deserialize<CapabilityInvokePayload>(
			"""{"kind":"actions","localId":"set-volume","operation":"execute"}""",
			PluginProtocolJson.Options);

		Assert.Multiple(() =>
		{
			Assert.That(json, Does.Contain("\"integrationId\":\"com.example.app.audio\""));
			Assert.That(actual!.IntegrationId, Is.EqualTo("com.example.app.audio"));
			Assert.That(fromOlderPeer!.IntegrationId, Is.Null);
		});
	}

	[Test]
	public void Declared_capability_round_trips_an_integration_id()
	{
		var capability = new DeclaredCapability
		{
			Kind = "actions",
			LocalId = "set-volume",
			VersionRange = new CapabilityVersionRange { Minimum = 1, Maximum = 1 },
			IntegrationId = "com.example.app.audio"
		};

		var json = Serialize(capability);
		var actual = JsonSerializer.Deserialize<DeclaredCapability>(json, PluginProtocolJson.Options);
		var fromOlderPeer = JsonSerializer.Deserialize<DeclaredCapability>(
			"""{"kind":"actions","localId":"set-volume","versionRange":{"minimum":1,"maximum":1}}""",
			PluginProtocolJson.Options);

		Assert.Multiple(() =>
		{
			Assert.That(json, Does.Contain("\"integrationId\":\"com.example.app.audio\""));
			Assert.That(actual!.IntegrationId, Is.EqualTo("com.example.app.audio"));
			Assert.That(fromOlderPeer!.IntegrationId, Is.Null);
		});
	}

	[Test]
	public void Host_invoke_payload_round_trips_an_integration_id()
	{
		var payload = new HostInvokePayload
			{ Api = "variables", Operation = "get", IntegrationId = "com.example.app.audio" };

		var json = Serialize(payload);
		var actual = JsonSerializer.Deserialize<HostInvokePayload>(json, PluginProtocolJson.Options);
		var fromOlderPeer = JsonSerializer.Deserialize<HostInvokePayload>(
			"""{"api":"variables","operation":"get"}""",
			PluginProtocolJson.Options);

		Assert.Multiple(() =>
		{
			Assert.That(json, Does.Contain("\"integrationId\":\"com.example.app.audio\""));
			Assert.That(actual!.IntegrationId, Is.EqualTo("com.example.app.audio"));
			Assert.That(fromOlderPeer!.IntegrationId, Is.Null);
		});
	}

	[Test]
	public void Plugin_session_request_round_trips_declared_integrations()
	{
		var request = SampleRequest() with
		{
			Integrations =
			[
				new DeclaredIntegration { Id = "com.example.app.audio", DisplayName = "Audio" },
				new DeclaredIntegration { Id = "com.example.app.lights" }
			]
		};

		var json = Serialize(request);
		var actual = JsonSerializer.Deserialize<PluginSessionRequest>(json, PluginProtocolJson.Options);

		Assert.Multiple(() =>
		{
			Assert.That(json,
				Does.Contain(
					"\"integrations\":[{\"id\":\"com.example.app.audio\",\"displayName\":\"Audio\"},{\"id\":\"com.example.app.lights\"}]"));
			Assert.That(actual!.Integrations, Has.Count.EqualTo(2));
			Assert.That(actual.Integrations![0], Is.EqualTo(request.Integrations![0]));
			Assert.That(actual.Integrations[1].DisplayName, Is.Null);
		});
	}

	[Test]
	public void Plugin_session_request_from_an_older_plugin_has_no_integrations()
	{
		var actual = JsonSerializer.Deserialize<PluginSessionRequest>(Serialize(SampleRequest()),
			PluginProtocolJson.Options);

		Assert.That(actual!.Integrations, Is.Null);
	}

	[Test]
	public void Plugin_session_response_round_trips_integration_results()
	{
		var response = SampleResponse() with
		{
			Integrations =
			[
				IntegrationNegotiationResult.Accept("com.example.app.audio"),
				IntegrationNegotiationResult.Reject("com.other.thing", IntegrationNegotiationReasons.IdNotAllowed)
			]
		};

		var json = Serialize(response);
		var actual = JsonSerializer.Deserialize<PluginSessionResponse>(json, PluginProtocolJson.Options);

		Assert.Multiple(() =>
		{
			Assert.That(json,
				Does.Contain(
					"\"integrations\":[{\"id\":\"com.example.app.audio\",\"accepted\":true,\"reason\":\"accepted\"},"
					+ "{\"id\":\"com.other.thing\",\"accepted\":false,\"reason\":\"id_not_allowed\"}]"));
			Assert.That(actual!.Integrations, Is.EqualTo(response.Integrations));
		});
	}

	[Test]
	public void Plugin_session_response_from_an_older_host_has_no_integrations()
	{
		var actual = JsonSerializer.Deserialize<PluginSessionResponse>(Serialize(SampleResponse()),
			PluginProtocolJson.Options);

		Assert.That(actual!.Integrations, Is.Null);
	}

	/// <summary>The reason codes are a wire vocabulary a host and a plugin both key off, so they are pinned
	/// as literals: renaming one is a wire break.</summary>
	[Test]
	public void Integration_negotiation_reasons_are_the_frozen_literals()
	{
		Assert.Multiple(() =>
		{
			Assert.That(IntegrationNegotiationReasons.All,
				Is.EqualTo(_frozenReasons));
			Assert.That(IntegrationNegotiationReasons.IsKnown("duplicate"), Is.True);
			Assert.That(IntegrationNegotiationReasons.IsKnown("Duplicate"), Is.False);
			Assert.That(IntegrationNegotiationReasons.IsKnown(null), Is.False);
		});
	}

	/// <summary>The reasons the host gives for a reserved legacy id or a manifest mismatch are additive: each
	/// is a known, rejection-only literal, so an older plugin that reads only <c>accepted</c> still works.</summary>
	[TestCase("not_trusted")]
	[TestCase("development_plugin")]
	[TestCase("not_in_manifest")]
	public void An_additive_rejection_reason_is_known_and_rejects(string reason)
	{
		var result = IntegrationNegotiationResult.Reject("app.macro-deck.obs", reason);

		Assert.Multiple(() =>
		{
			Assert.That(IntegrationNegotiationReasons.IsKnown(reason), Is.True);
			Assert.That(result.Accepted, Is.False);
			Assert.That(Serialize(result),
				Is.EqualTo($$"""{"id":"app.macro-deck.obs","accepted":false,"reason":"{{reason}}"}"""));
		});
	}

	[Test]
	public void Reject_refuses_the_accepted_reason()
	{
		Assert.Throws<ArgumentException>(() =>
			IntegrationNegotiationResult.Reject("com.example.app", IntegrationNegotiationReasons.Accepted));
	}

	[Test]
	public void Multiple_integrations_is_a_defined_host_api_feature()
	{
		Assert.Multiple(() =>
		{
			Assert.That(HostApiFeatures.MultipleIntegrations, Is.EqualTo("integrations.multiple"));
			// Granted now that the host negotiates, registers and routes integrations.
			Assert.That(HostApiFeatures.All, Does.Contain(HostApiFeatures.MultipleIntegrations));
		});
	}

	private static string Serialize<T>(T value)
	{
		return JsonSerializer.Serialize(value, PluginProtocolJson.Options);
	}

	private static PluginSessionRequest SampleRequest()
	{
		return new PluginSessionRequest
		{
			RequestedVersion = new ProtocolVersionRange { Minimum = 1, Maximum = 1 },
			Capabilities =
			[
				new DeclaredCapability
				{
					Kind = "actions",
					LocalId = "set-volume",
					VersionRange = new CapabilityVersionRange { Minimum = 1, Maximum = 1 }
				}
			]
		};
	}

	private static PluginSessionResponse SampleResponse()
	{
		return new PluginSessionResponse
		{
			SessionId = SampleSessionId,
			SessionToken = "opaque-token",
			NegotiatedVersion = 1,
			Capabilities =
			[
				CapabilityNegotiationResult.Accept("actions", 1),
				CapabilityNegotiationResult.Reject("weather", "unsupported")
			],
			Limits = SampleLimits(),
			Timeouts = SampleTimeouts()
		};
	}

	private static PluginProtocolLimitsDescriptor SampleLimits()
	{
		return new PluginProtocolLimitsDescriptor
		{
			MaxMessageBytes = ProtocolLimits.MaxMessageBytes,
			MaxAssetBytes = ProtocolLimits.MaxAssetBytes,
			MaxAssetChunkBytes = ProtocolLimits.MaxAssetChunkBytes,
			MaxInboundQueueDepth = ProtocolLimits.MaxInboundQueueDepth,
			MaxOutboundQueueDepth = ProtocolLimits.MaxOutboundQueueDepth,
			QueueHighWatermark = ProtocolLimits.QueueHighWatermark,
			QueueLowWatermark = ProtocolLimits.QueueLowWatermark,
			MaxConcurrentInvocations = ProtocolLimits.MaxConcurrentInvocations,
			MaxDeclaredCapabilities = ProtocolLimits.MaxDeclaredCapabilities,
			MaxIdempotencyKeyLength = ProtocolLimits.MaxIdempotencyKeyLength,
			MaxErrorMessageLength = ProtocolLimits.MaxErrorMessageLength,
			MaxErrorDetailEntries = ProtocolLimits.MaxErrorDetailEntries,
			MaxJsonDepth = ProtocolLimits.MaxJsonDepth,
			MaxSessionsPerPlugin = ProtocolLimits.MaxSessionsPerPlugin,
			MaxLogEventsPerBatch = ProtocolLimits.MaxLogEventsPerBatch,
			MaxLogMessageLength = ProtocolLimits.MaxLogMessageLength,
			MaxLogPropertiesPerEvent = ProtocolLimits.MaxLogPropertiesPerEvent,
			MaxLogPropertyNameLength = ProtocolLimits.MaxLogPropertyNameLength,
			MaxLogPropertyValueLength = ProtocolLimits.MaxLogPropertyValueLength,
			MaxLogSourceContextLength = ProtocolLimits.MaxLogSourceContextLength,
			MaxLogExceptionLength = ProtocolLimits.MaxLogExceptionLength,
			MaxLogExceptionDepth = ProtocolLimits.MaxLogExceptionDepth,
			MaxLogInboundQueueDepth = ProtocolLimits.MaxLogInboundQueueDepth,
			MaxLogEventsPerSecond = ProtocolLimits.MaxLogEventsPerSecond,
			MaxLogEventBurst = ProtocolLimits.MaxLogEventBurst
		};
	}

	private static PluginProtocolTimeoutsDescriptor SampleTimeouts()
	{
		return new PluginProtocolTimeoutsDescriptor
		{
			Handshake = ProtocolTimeouts.Handshake,
			DefaultRequest = ProtocolTimeouts.DefaultRequest,
			CapabilityInvoke = ProtocolTimeouts.CapabilityInvoke,
			AssetUpload = ProtocolTimeouts.AssetUpload,
			KeepAliveInterval = ProtocolTimeouts.KeepAliveInterval,
			KeepAliveTimeout = ProtocolTimeouts.KeepAliveTimeout,
			SessionResumeWindow = ProtocolTimeouts.SessionResumeWindow,
			GracefulClose = ProtocolTimeouts.GracefulClose
		};
	}
}
