using MacroDeckHost.Infrastructure.Variables;
using MacroDeckHost.Integrations.Weather;
using MacroDeck.Sdk;
using MacroDeck.Sdk.ConfigFlow;
using MacroDeck.Sdk.Decks;
using MacroDeck.Sdk.Events;
using MacroDeck.Sdk.Notifications;
using MacroDeck.Sdk.Scripts;
using MacroDeck.Sdk.Ui;
using MacroDeck.Sdk.Variables;
using MacroDeck.Sdk.Widgets;
using MacroDeckHost.Integrations.Weather.Configuration;
using MacroDeckHost.Integrations.Weather.Protocol;
using MacroDeckHost.Integrations.Weather.Providers;

namespace MacroDeckHost.Tests.UnitTests.Weather;

[TestFixture]
internal sealed class WeatherIntegrationTests
{
	[Test]
	public async Task The_widget_shows_the_configuration_name_rather_than_the_configured_location_value()
	{
		var context = new FakeContext();
		var entryId = context.ConfigStore.AddEntry("Office", "52.52", "13.41");
		context.ConfigStore.SetDisplayName(entryId, "52.52, 13.41");

		using var integration = new WeatherIntegration(new FakeOpenMeteoClient());
		await integration.InitializeAsync(context);

		var snapshot = await integration.GetStation(entryId.ToString())!.GetSnapshotAsync(CancellationToken.None);
		await integration.ShutdownAsync();

		Assert.That(snapshot.LocationName, Is.EqualTo("Office"));
	}

	[Test]
	public async Task A_configuration_with_no_title_of_its_own_falls_back_to_the_stored_location_value()
	{
		var context = new FakeContext();
		var entryId = context.ConfigStore.AddEntry("   ", "52.52", "13.41");
		context.ConfigStore.SetDisplayName(entryId, "52.52, 13.41");

		using var integration = new WeatherIntegration(new FakeOpenMeteoClient());
		await integration.InitializeAsync(context);

		var snapshot = await integration.GetStation(entryId.ToString())!.GetSnapshotAsync(CancellationToken.None);
		await integration.ShutdownAsync();

		Assert.That(snapshot.LocationName, Is.EqualTo("52.52, 13.41"));
	}

	[Test]
	public async Task Renaming_a_configuration_keeps_the_weather_it_already_had()
	{
		var context = new FakeContext();
		var entryId = context.ConfigStore.AddEntry("Berlin", "52.52", "13.41");
		var client = new FakeOpenMeteoClient { Forecast = ForecastWith(21) };

		using var integration = new WeatherIntegration(client);
		await integration.InitializeAsync(context);
		await ((WeatherStation)integration.GetStation(entryId.ToString())!).RefreshAsync(CancellationToken.None);

		context.ConfigStore.Rename(entryId, "Office");
		await integration.ShutdownAsync();
		await integration.InitializeAsync(context);

		var snapshot = await integration.GetStation(entryId.ToString())!.GetSnapshotAsync(CancellationToken.None);
		await integration.ShutdownAsync();

		Assert.Multiple(() =>
		{
			Assert.That(snapshot.IsAvailable, Is.True);
			Assert.That(snapshot.Temperature, Is.EqualTo(21.0));
			Assert.That(snapshot.LocationName, Is.EqualTo("Office"));
		});
	}

	[Test]
	public async Task Moving_a_configuration_to_new_coordinates_does_not_keep_the_old_location_weather()
	{
		var context = new FakeContext();
		var entryId = context.ConfigStore.AddEntry("Berlin", "52.52", "13.41");
		var client = new FakeOpenMeteoClient { Forecast = ForecastWith(21) };

		using var integration = new WeatherIntegration(client);
		await integration.InitializeAsync(context);
		await ((WeatherStation)integration.GetStation(entryId.ToString())!).RefreshAsync(CancellationToken.None);

		context.ConfigStore.Move(entryId, "35.68", "139.69");
		client.Forecast = ForecastWith(30);
		await integration.ShutdownAsync();
		await integration.InitializeAsync(context);

		var snapshot = await integration.GetStation(entryId.ToString())!.GetSnapshotAsync(CancellationToken.None);
		await integration.ShutdownAsync();

		Assert.That(snapshot.Temperature, Is.Not.EqualTo(21.0));
	}

	[Test]
	public async Task Initializing_without_a_location_starts_no_refresh_loop()
	{
		var context = new FakeContext();

		using var integration = new WeatherIntegration(new FakeOpenMeteoClient());
		await integration.InitializeAsync(context);
		var refreshing = integration.IsRefreshing;
		await integration.ShutdownAsync();

		Assert.That(refreshing, Is.False, "an unconfigured weather must not keep a 15 minute loop on a 24/7 host");
	}

	[Test]
	public async Task The_refresh_loop_starts_with_the_first_location_and_stops_when_the_last_one_is_removed()
	{
		var context = new FakeContext();
		var entryId = context.ConfigStore.AddEntry("Berlin", "52.52", "13.41");

		using var integration = new WeatherIntegration(new FakeOpenMeteoClient());
		await integration.InitializeAsync(context);
		var refreshingWithLocation = integration.IsRefreshing;

		// Removing an entry reinitializes the integration: shut down, then initialized again.
		await integration.ShutdownAsync();
		var refreshingAfterShutdown = integration.IsRefreshing;
		context.ConfigStore.Remove(entryId);
		await integration.InitializeAsync(context);
		var refreshingWithoutLocation = integration.IsRefreshing;
		await integration.ShutdownAsync();

		Assert.Multiple(() =>
		{
			Assert.That(refreshingWithLocation, Is.True);
			Assert.That(refreshingAfterShutdown, Is.False);
			Assert.That(refreshingWithoutLocation, Is.False);
		});
	}

	internal static OpenMeteoForecastResponse ForecastWith(double temperature)
	{
		return new OpenMeteoForecastResponse
		{
			Current = new OpenMeteoCurrent
			{
				Temperature = temperature,
				ApparentTemperature = temperature,
				WeatherCode = 0,
				IsDay = 1
			}
		};
	}

	internal sealed class FakeConfig : IIntegrationConfig
	{
		private readonly List<ConfigEntrySnapshot> _entries = [];
		private readonly Dictionary<(Guid, string), string?> _values = [];

		public Guid AddEntry(string title, string latitude, string longitude)
		{
			var id = Guid.NewGuid();
			_entries.Add(new ConfigEntrySnapshot(id, title));
			_values[(id, WeatherConfigKeys.Latitude)] = latitude;
			_values[(id, WeatherConfigKeys.Longitude)] = longitude;
			_values[(id, WeatherConfigKeys.Unit)] = "celsius";

			return id;
		}

		public void SetDisplayName(Guid entryId, string displayName)
		{
			_values[(entryId, WeatherConfigKeys.DisplayName)] = displayName;
		}

		public void Remove(Guid entryId)
		{
			_entries.RemoveAll(entry => entry.Id == entryId);
		}

		public void Rename(Guid entryId, string title)
		{
			var index = _entries.FindIndex(entry => entry.Id == entryId);
			_entries[index] = new ConfigEntrySnapshot(entryId, title);
		}

		public void Move(Guid entryId, string latitude, string longitude)
		{
			_values[(entryId, WeatherConfigKeys.Latitude)] = latitude;
			_values[(entryId, WeatherConfigKeys.Longitude)] = longitude;
		}

		public Task<IReadOnlyList<ConfigEntrySnapshot>> GetEntriesAsync(CancellationToken cancellationToken = default)
		{
			return Task.FromResult<IReadOnlyList<ConfigEntrySnapshot>>(_entries.ToList());
		}

		public Task<string?> GetStringAsync(Guid entryId, string key, CancellationToken cancellationToken = default)
		{
			return Task.FromResult(_values.GetValueOrDefault((entryId, key)));
		}

		public Task<string?> GetSecretAsync(Guid entryId, string key, CancellationToken cancellationToken = default)
		{
			throw new NotSupportedException();
		}

		public Task SetStringAsync(
			Guid entryId,
			string key,
			string? value,
			CancellationToken cancellationToken = default)
		{
			throw new NotSupportedException();
		}

		public Task SetSecretAsync(
			Guid entryId,
			string key,
			string value,
			CancellationToken cancellationToken = default)
		{
			throw new NotSupportedException();
		}
	}

	internal sealed class FakeContext : IIntegrationContext
	{
		public FakeConfig ConfigStore { get; } = new();

		public IIntegrationConfig Config => ConfigStore;

		public IVariableApi Variables { get; } = new IntegrationVariableApi(WeatherIntegration.IntegrationId, null!);

		public IUserVariableApi UserVariables => throw new NotSupportedException();

		public IDeckNavigator Deck => throw new NotSupportedException();

		public IScriptApi Scripts => throw new NotSupportedException();

		public IWidgetApi Widgets => throw new NotSupportedException();

		public IEventPublisher Events => throw new NotSupportedException();

		public IUserNotifier Notifications => throw new NotSupportedException();

		public IUiResourceRegistry UiResources { get; init; } = null!;
	}
}
