using MacroDeckHost.Application.Integrations;
using MacroDeckHost.Application.Persistence;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.Identity;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using MacroDeck.Localization;

namespace MacroDeckHost.Tests.UnitTests.Integrations;

[TestFixture]
internal sealed class IntegrationRegistryRegistrationTests
{
	private static readonly ILogger _logger = Log.Logger;

	private IntegrationRegistry _registry = null!;

	[SetUp]
	public void SetUp()
	{
		var scopeFactory = new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
		_registry = new IntegrationRegistry(scopeFactory, new FakeIntegrationStateStore(), _logger);
	}

	[Test]
	public async Task A_valid_integration_registers_and_appears_in_Integrations()
	{
		var integration = new FakeIntegration
		{
			Id = "app.macro-deck.obs",
			Actions = [new StubAction("set-scene")]
		};

		var result = await _registry.RegisterAsync(integration);

		Assert.Multiple(() =>
		{
			Assert.That(result.Registered, Is.True);
			Assert.That(_registry.Integrations, Does.Contain(integration));
		});
	}

	[Test]
	public async Task A_duplicate_integration_id_is_rejected_and_the_first_registration_wins()
	{
		var first = new FakeIntegration { Id = "app.macro-deck.obs", Name = "First" };
		var second = new FakeIntegration { Id = "app.macro-deck.obs", Name = "Second" };

		await _registry.RegisterAsync(first);
		var result = await _registry.RegisterAsync(second);

		Assert.Multiple(() =>
		{
			Assert.That(result.Registered, Is.False);
			Assert.That(result.Failure, Is.EqualTo(IntegrationRegistrationFailure.DuplicateIntegrationId));
			Assert.That(_registry.Integrations, Does.Contain(first));
			Assert.That(_registry.Integrations, Does.Not.Contain(second));
		});
	}

	[Test]
	public async Task An_integration_with_a_duplicate_action_id_is_rejected_and_never_registered()
	{
		var integration = new FakeIntegration
		{
			Id = "app.macro-deck.obs",
			Actions = [new StubAction("set-scene"), new StubAction("set-scene")]
		};

		var result = await _registry.RegisterAsync(integration);

		Assert.Multiple(() =>
		{
			Assert.That(result.Registered, Is.False);
			Assert.That(result.Failure, Is.EqualTo(IntegrationRegistrationFailure.InvalidCapabilityIds));
			Assert.That(_registry.Integrations, Does.Not.Contain(integration));
			Assert.That(result.Describe(), Does.Contain("set-scene"));
		});
	}

	[Test]
	public async Task FindAction_by_qualified_id_resolves_the_same_action_as_by_pair()
	{
		var action = new StubAction("set-scene");
		var integration = new FakeIntegration { Id = "app.macro-deck.obs", Actions = [action] };
		await _registry.RegisterAsync(integration);

		var byPair = _registry.FindAction("app.macro-deck.obs", "set-scene");
		var byQualifiedId = _registry.FindAction(QualifiedId.Create("app.macro-deck.obs", "set-scene"));

		Assert.Multiple(() =>
		{
			Assert.That(byQualifiedId, Is.SameAs(action));
			Assert.That(byQualifiedId, Is.SameAs(byPair));
		});
	}

	[Test]
	public async Task GetActions_returns_a_descriptor_qualified_as_integration_and_action()
	{
		var integration = new FakeIntegration
		{
			Id = "app.macro-deck.obs",
			Actions = [new StubAction("set-scene")]
		};
		await _registry.RegisterAsync(integration);

		var descriptor = _registry.GetActions().Single();

		Assert.That(descriptor.Id.ToString(), Is.EqualTo("app.macro-deck.obs::set-scene"));
	}

	[Test]
	public async Task GetActions_excludes_an_action_restricted_to_other_platforms()
	{
		var otherPlatforms = MacroDeckPlatform.All & ~MacroDeckIntegrationAttribute.Current;
		var integration = new FakeIntegration
		{
			Id = "app.macro-deck.obs",
			Actions = [new StubAction("hibernate", otherPlatforms), new StubAction("set-scene")]
		};
		await _registry.RegisterAsync(integration);

		var descriptors = _registry.GetActions();

		Assert.That(descriptors.Select(d => d.Id.LocalId), Is.EquivalentTo(["set-scene"]));
	}

	[Test]
	public async Task FindAction_does_not_return_an_action_restricted_to_other_platforms()
	{
		var otherPlatforms = MacroDeckPlatform.All & ~MacroDeckIntegrationAttribute.Current;
		var integration = new FakeIntegration
		{
			Id = "app.macro-deck.obs",
			Actions = [new StubAction("hibernate", otherPlatforms)]
		};
		await _registry.RegisterAsync(integration);

		Assert.Multiple(() =>
		{
			Assert.That(_registry.FindAction("app.macro-deck.obs", "hibernate"), Is.Null);
			Assert.That(_registry.FindAction(QualifiedId.Create("app.macro-deck.obs", "hibernate")), Is.Null);
		});
	}

	[Test]
	public async Task FindAction_returns_an_action_named_for_this_platform()
	{
		var integration = new FakeIntegration
		{
			Id = "app.macro-deck.obs",
			Actions = [new StubAction("set-scene", MacroDeckIntegrationAttribute.Current)]
		};
		await _registry.RegisterAsync(integration);

		Assert.That(_registry.FindAction("app.macro-deck.obs", "set-scene"), Is.Not.Null);
	}

	[Test]
	public async Task Unregistering_an_unknown_integration_reports_false()
	{
		var result = await _registry.UnregisterAsync("app.macro-deck.never-registered");

		Assert.That(result, Is.False);
	}

	[Test]
	public async Task Unregistering_a_registered_integration_removes_it_and_reports_true()
	{
		var integration = new FakeIntegration { Id = "app.macro-deck.obs" };
		await _registry.RegisterAsync(integration);

		var result = await _registry.UnregisterAsync(integration.Id);

		Assert.Multiple(() =>
		{
			Assert.That(result, Is.True);
			Assert.That(_registry.Integrations, Does.Not.Contain(integration));
		});
	}

	[Test]
	public async Task Unregistering_an_integration_preserves_its_enabled_state()
	{
		var integration = new FakeIntegration { Id = "app.macro-deck.obs" };
		await _registry.RegisterAsync(integration);
		_registry.SetEnabled(integration.Id, false);

		await _registry.UnregisterAsync(integration.Id);
		await _registry.RegisterAsync(new FakeIntegration { Id = integration.Id });

		Assert.That(_registry.IsEnabled(integration.Id), Is.False);
	}

	[Test]
	public async Task Reregistering_the_same_plugin_id_replaces_the_existing_adapter()
	{
		var first = new FakeIntegration { Id = "com.example.plugin", Name = "First" };
		var second = new FakeIntegration { Id = "com.example.plugin", Name = "Second" };

		await _registry.RegisterAsync(first, IntegrationOrigin.Plugin);
		var result = await _registry.RegisterAsync(second, IntegrationOrigin.Plugin);

		Assert.Multiple(() =>
		{
			Assert.That(result.Registered, Is.True);
			Assert.That(_registry.Integrations, Does.Not.Contain(first));
			Assert.That(_registry.Integrations, Does.Contain(second));
		});
	}

	[Test]
	public async Task Reregistering_the_same_plugin_id_preserves_its_enabled_state()
	{
		var first = new FakeIntegration { Id = "com.example.plugin" };
		await _registry.RegisterAsync(first, IntegrationOrigin.Plugin);
		_registry.SetEnabled(first.Id, false);

		var second = new FakeIntegration { Id = "com.example.plugin" };
		await _registry.RegisterAsync(second, IntegrationOrigin.Plugin);

		Assert.That(_registry.IsEnabled(second.Id), Is.False);
	}

	[Test]
	public async Task A_plugin_id_colliding_with_a_built_in_integration_is_still_rejected()
	{
		var builtIn = new FakeIntegration { Id = "app.macro-deck.obs", Name = "Built-in" };
		var plugin = new FakeIntegration { Id = "app.macro-deck.obs", Name = "Plugin" };

		await _registry.RegisterAsync(builtIn);
		var result = await _registry.RegisterAsync(plugin, IntegrationOrigin.Plugin);

		Assert.Multiple(() =>
		{
			Assert.That(result.Registered, Is.False);
			Assert.That(result.Failure, Is.EqualTo(IntegrationRegistrationFailure.DuplicateIntegrationId));
			Assert.That(_registry.Integrations, Does.Contain(builtIn));
			Assert.That(_registry.Integrations, Does.Not.Contain(plugin));
		});
	}

	[Test]
	public async Task A_plugin_cannot_replace_an_integration_another_plugin_owns()
	{
		var fromA = new FakeIntegration { Id = "com.example.shared", Name = "A" };
		var fromB = new FakeIntegration { Id = "com.example.shared", Name = "B" };

		await _registry.RegisterAsync(fromA, IntegrationOrigin.Plugin, OwnedBy("com.example.a"));
		var result = await _registry.RegisterAsync(fromB, IntegrationOrigin.Plugin, OwnedBy("com.example.b"));

		Assert.Multiple(() =>
		{
			Assert.That(result.Registered, Is.False);
			Assert.That(result.Failure, Is.EqualTo(IntegrationRegistrationFailure.DuplicateIntegrationId));
			Assert.That(_registry.Integrations, Does.Contain(fromA));
			Assert.That(_registry.Integrations, Does.Not.Contain(fromB));
		});
	}

	[Test]
	public async Task A_plugin_without_a_stated_owner_cannot_replace_an_integration_another_plugin_owns()
	{
		var fromA = new FakeIntegration { Id = "com.example.a" };
		var fromB = new FakeIntegration { Id = "com.example.a" };

		await _registry.RegisterAsync(fromA, IntegrationOrigin.Plugin);
		var result = await _registry.RegisterAsync(fromB, IntegrationOrigin.Plugin, OwnedBy("com.example.b"));

		Assert.Multiple(() =>
		{
			Assert.That(result.Registered, Is.False);
			Assert.That(_registry.Integrations, Does.Contain(fromA));
		});
	}

	[Test]
	public async Task A_plugin_replaces_its_own_integration_and_keeps_its_enabled_state()
	{
		var first = new FakeIntegration { Id = "com.example.plugin.lights", Name = "First" };
		await _registry.RegisterAsync(first, IntegrationOrigin.Plugin, OwnedBy("com.example.plugin"));
		_registry.SetEnabled(first.Id, false);

		var second = new FakeIntegration { Id = "com.example.plugin.lights", Name = "Second" };
		var result = await _registry.RegisterAsync(second, IntegrationOrigin.Plugin, OwnedBy("com.example.plugin"));

		Assert.Multiple(() =>
		{
			Assert.That(result.Registered, Is.True);
			Assert.That(_registry.Integrations, Does.Contain(second));
			Assert.That(_registry.Integrations, Does.Not.Contain(first));
			Assert.That(_registry.IsEnabled(second.Id), Is.False);
		});
	}

	[Test]
	public async Task A_stated_owner_equal_to_the_id_matches_a_registration_that_stated_none()
	{
		var first = new FakeIntegration { Id = "com.example.plugin" };
		var second = new FakeIntegration { Id = "com.example.plugin" };

		await _registry.RegisterAsync(first, IntegrationOrigin.Plugin);
		var result = await _registry.RegisterAsync(second, IntegrationOrigin.Plugin, OwnedBy("com.example.plugin"));

		Assert.That(result.Registered, Is.True);
	}

	[Test]
	public async Task Two_owners_racing_for_one_id_leave_exactly_one_coherent_winner()
	{
		const string id = "com.example.shared";
		for (var round = 0; round < 300; round++)
		{
			var registry = NewRegistry();
			var fromA = new FakeIntegration { Id = id, Name = "A" };
			var fromB = new FakeIntegration { Id = id, Name = "B" };
			using var start = new ManualResetEventSlim();

			var registerA = Task.Run(() =>
			{
				start.Wait();
				return registry.RegisterAsync(fromA, IntegrationOrigin.Plugin, OwnedBy("com.example.a"));
			});
			var registerB = Task.Run(() =>
			{
				start.Wait();
				return registry.RegisterAsync(fromB, IntegrationOrigin.Plugin, OwnedBy("com.example.b"));
			});
			start.Set();
			var results = await Task.WhenAll(registerA, registerB);

			Assert.That(results.Count(result => result.Registered),
				Is.EqualTo(1),
				$"round {round}: exactly one owner may win");

			var aWon = results[0].Registered;
			var winnerOwner = aWon ? "com.example.a" : "com.example.b";
			var loserOwner = aWon ? "com.example.b" : "com.example.a";
			var winner = aWon ? fromA : fromB;

			Assert.Multiple(() =>
			{
				Assert.That(registry.Integrations, Is.EqualTo(new[] { winner }), $"round {round}");
				Assert.That(registry.TryGetOrigin(id, out var origin) && origin == IntegrationOrigin.Plugin,
					Is.True,
					$"round {round}");
			});

			var loserRetry = await registry.RegisterAsync(new FakeIntegration { Id = id },
				IntegrationOrigin.Plugin,
				OwnedBy(loserOwner));
			var winnerRetry = await registry.RegisterAsync(new FakeIntegration { Id = id },
				IntegrationOrigin.Plugin,
				OwnedBy(winnerOwner));

			Assert.Multiple(() =>
			{
				Assert.That(loserRetry.Registered, Is.False, $"round {round}: the stored owner is the winner's");
				Assert.That(winnerRetry.Registered, Is.True, $"round {round}: the stored owner is the winner's");
			});
		}
	}

	[Test]
	public async Task Unregistering_while_registering_never_leaves_an_integration_without_its_origin()
	{
		const string id = "com.example.plugin";
		for (var round = 0; round < 300; round++)
		{
			var registry = NewRegistry();
			await registry.RegisterAsync(new FakeIntegration { Id = id }, IntegrationOrigin.Plugin);
			using var start = new ManualResetEventSlim();

			var unregister = Task.Run(() =>
			{
				start.Wait();
				return registry.UnregisterAsync(id);
			});
			var register = Task.Run(() =>
			{
				start.Wait();
				return registry.RegisterAsync(new FakeIntegration { Id = id }, IntegrationOrigin.Plugin);
			});
			start.Set();
			await Task.WhenAll(unregister, register);

			var present = registry.Integrations.Any(integration => integration.Id == id);
			Assert.That(registry.TryGetOrigin(id, out _), Is.EqualTo(present), $"round {round}");
		}
	}

	private static IntegrationRegistry NewRegistry()
	{
		var scopeFactory = new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
		return new IntegrationRegistry(scopeFactory, new FakeIntegrationStateStore(), _logger);
	}

	private static IntegrationMetadata OwnedBy(string pluginId)
	{
		return new IntegrationMetadata { OwnerPluginId = pluginId };
	}

	private sealed class FakeIntegrationStateStore : IIntegrationStateStore
	{
		private Dictionary<string, bool> _states = new();

		public IReadOnlyDictionary<string, bool> Load()
		{
			return _states;
		}

		public void Save(IReadOnlyDictionary<string, bool> states)
		{
			_states = new Dictionary<string, bool>(states);
		}
	}

	private sealed class FakeIntegration : IIntegration
	{
		public string Id { get; init; } = "app.macro-deck.test";
		public LocalizedText Name { get; init; } = "Test";
		public string Version => "1.0.0";
		public IReadOnlyList<IActionDefinition> Actions { get; init; } = [];
		public bool IsInitialized => true;

		public Task InitializeAsync(IIntegrationContext context)
		{
			return Task.CompletedTask;
		}

		public Task ShutdownAsync()
		{
			return Task.CompletedTask;
		}
	}

	private sealed class StubAction : IActionDefinition
	{
		public StubAction(string id, MacroDeckPlatform platforms = MacroDeckPlatform.All)
		{
			Id = id;
			Platforms = platforms;
		}

		public string Id { get; }
		public LocalizedText Name => Id;
		public LocalizedText Description => string.Empty;
		public IReadOnlyList<ActionParameter> Parameters => [];
		public MacroDeckPlatform Platforms { get; }

		public IActionExecutor CreateExecutor()
		{
			throw new NotSupportedException();
		}
	}
}
