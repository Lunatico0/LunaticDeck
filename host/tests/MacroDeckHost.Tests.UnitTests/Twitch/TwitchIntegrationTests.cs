using System.Globalization;
using System.Text;
using MacroDeckHost.Infrastructure.SystemIntegrations;
using MacroDeckHost.Integrations.Twitch;
using MacroDeckHost.Integrations.Twitch.Auth;
using MacroDeckHost.Integrations.Twitch.Configuration;
using MacroDeckHost.Integrations.Twitch.Connections;
using MacroDeckHost.Integrations.Twitch.Variables;
using MacroDeckHost.Tests.UnitTests.Streaming;
using MacroDeckHost.Tests.UnitTests.TestSupport;
using MacroDeckHost.Tests.UnitTests.Twitch.Chat;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Variables;
using Serilog;
using Serilog.Core;

namespace MacroDeckHost.Tests.UnitTests.Twitch;

[TestFixture]
internal sealed class TwitchIntegrationTests
{
	private TwitchIntegration _integration = null!;

	[SetUp]
	public void SetUp()
	{
		_integration = new TwitchIntegration();
	}

	[TearDown]
	public void TearDown()
	{
		_integration.Dispose();
	}

	[Test]
	public void The_integration_is_identified()
	{
		Assert.Multiple(() =>
		{
			Assert.That(_integration.Id, Is.EqualTo("app.macro-deck.twitch"));
			Assert.That(TestLocalization.Resolve(_integration.Name), Is.EqualTo("Twitch"));
			Assert.That(typeof(TwitchIntegration).GetCustomAttributes(typeof(MacroDeckIntegrationAttribute), false),
				Is.Not.Empty);
		});
	}

	[Test]
	public void The_host_discovery_finds_the_integration_and_can_construct_it()
	{
		var discovered = BuiltInIntegrations.Discover(Log.Logger);

		var twitch = discovered.OfType<TwitchIntegration>().SingleOrDefault();

		Assert.That(twitch, Is.Not.Null, "the Twitch integration was not discovered");
	}

	[Test]
	public void The_brand_icon_is_an_svg()
	{
		var icon = Encoding.UTF8.GetString(_integration.GetIcon());

		Assert.Multiple(() =>
		{
			Assert.That(_integration.IconMimeType, Is.EqualTo("image/svg+xml"));
			Assert.That(icon, Does.Contain("<svg"));
		});
	}

	[Test]
	public void The_brand_icon_keeps_its_colour_in_readers_that_ignore_stylesheets()
	{
		var icon = Encoding.UTF8.GetString(_integration.GetIcon());

		Assert.Multiple(() =>
		{
			Assert.That(icon, Does.Not.Contain("<style"));
			Assert.That(icon, Does.Contain("fill=\"#6441a5\""));
		});
	}

	[Test]
	public void Shutdown_is_safe_without_a_connection()
	{
		Assert.DoesNotThrowAsync(() => _integration.ShutdownAsync());
	}

	[Test]
	public void DeclaredVariables_is_a_template_when_nothing_is_configured()
	{
		Assert.Multiple(() =>
		{
			Assert.That(_integration.VariablesDependOnConfiguration, Is.True);
			Assert.That(_integration.Variables, Is.Empty);
			Assert.That(_integration.DeclaredVariables, Is.Not.Empty);
			Assert.That(_integration.DeclaredVariables.Select(v => v.Name),
				Is.All.Contains(VariableNameTemplate.Placeholder("account")));
		});
	}

	[Test]
	public async Task DeclaredVariables_is_the_real_per_account_set_once_connected()
	{
		var manager = new TwitchAccountManager(() => new FakeTwitchOAuthClient(),
			new LoggerConfiguration().CreateLogger(),
			(_, _) => new FakeTwitchHelixClient());
		var config = new RecordingIntegrationConfig();
		config.AddEntry("Twitch (streamer)",
			new Dictionary<string, string?>(StringComparer.Ordinal)
			{
				[TwitchConfigKeys.ClientId] = "client-id",
				[TwitchConfigKeys.UserId] = "111",
				[TwitchConfigKeys.Login] = "streamer",
				[TwitchConfigKeys.DisplayName] = "Streamer",
				[TwitchConfigKeys.Scopes] = TwitchScopes.Requested,
				[TwitchConfigKeys.ExpiresAt] =
					DateTimeOffset.UtcNow.AddHours(4).ToString("o", CultureInfo.InvariantCulture)
			},
			new Dictionary<string, string>(StringComparer.Ordinal)
			{
				[TwitchConfigKeys.AccessToken] = "access",
				[TwitchConfigKeys.RefreshToken] = "refresh"
			});
		await manager.ReloadAsync(config);

		using var integration = new TwitchIntegration(manager);

		var configuration = integration.DeclaredVariables[0].Configuration;
		Assert.Multiple(() =>
		{
			Assert.That(integration.VariablesDependOnConfiguration, Is.True);
			Assert.That(configuration?.Key, Is.EqualTo("streamer"));
			Assert.That(configuration?.Name.Literal, Is.EqualTo("Streamer"));
			Assert.That(integration.DeclaredVariables,
				Is.EqualTo(TwitchVariables.Declare("streamer", configuration)));
			Assert.That(integration.DeclaredVariables.Select(v => v.Name),
				Has.None.Contains(VariableNameTemplate.PlaceholderStart));
		});
	}

	[Test]
	public async Task Initializing_without_an_account_starts_no_chat_timer()
	{
		var config = new RecordingIntegrationConfig();
		using var integration = new TwitchIntegration(NewManager());

		await integration.InitializeAsync(StreamingContext(config));
		var running = integration.IsChatPumpRunning;
		await integration.ShutdownAsync();

		Assert.That(running, Is.False, "an unconfigured Twitch must not tick every 250 ms on a 24/7 host");
	}

	[Test]
	public async Task The_chat_timer_starts_with_the_first_account_and_stops_when_the_last_one_is_removed()
	{
		var config = new RecordingIntegrationConfig();
		TwitchChatTestSupport.AddAccount(config, "111", "streamer");
		using var integration = new TwitchIntegration(NewManager());

		await integration.InitializeAsync(StreamingContext(config));
		var runningWithAccount = integration.IsChatPumpRunning;

		// Removing an entry reinitializes an integration that cannot reload it on its own.
		await integration.ShutdownAsync();
		var runningAfterShutdown = integration.IsChatPumpRunning;
		config.Entries.Clear();
		await integration.InitializeAsync(StreamingContext(config));
		var runningWithoutAccount = integration.IsChatPumpRunning;
		await integration.ShutdownAsync();

		Assert.Multiple(() =>
		{
			Assert.That(runningWithAccount, Is.True);
			Assert.That(runningAfterShutdown, Is.False);
			Assert.That(runningWithoutAccount, Is.False);
		});
	}

	private static TwitchAccountManager NewManager()
	{
		return new TwitchAccountManager(() => new FakeTwitchOAuthClient(),
			Logger.None,
			(_, _) => new FakeTwitchHelixClient());
	}

	private static FakeStreamingContext StreamingContext(RecordingIntegrationConfig config)
	{
		return new FakeStreamingContext(TwitchIntegration.IntegrationId, typeof(TwitchIntegration))
		{
			Config = config,
			Events = new RecordingTwitchEventPublisher()
		};
	}
}
