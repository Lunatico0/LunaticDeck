using MacroDeck.Localization;
using MacroDeck.Sdk.Locale;
using MacroDeckHost.Application.Services;
using MacroDeckHost.Application.Ui.Handlers;
using MacroDeckHost.Application.Ui.Transport.Messages.Localization;

namespace MacroDeckHost.Tests.UnitTests.Ui;

public class GetLocalizationRequestMessageHandlerTests
{
	private sealed class NoSystemHourCycle : ISystemHourCycleReader
	{
		public string? Read()
		{
			return null;
		}
	}

	private sealed class FakeLocalizationPreferenceService : IAppPreferenceService
	{
		public string Culture { get; set; } = "en";

		public string TimeFormat { get; set; } = AppPreferenceService.TimeFormatSystem;

		public Task<LocalizationSettings> GetLocalization()
		{
			return Task.FromResult(new LocalizationSettings(Culture));
		}

		public int Saves { get; private set; }

		public Task<LocalizationSettings> SetLocalization(string? culture)
		{
			Saves++;
			throw new NotSupportedException();
		}

		public Task<string> GetTimeFormat()
		{
			return Task.FromResult(TimeFormat);
		}

		public Task<string> SetTimeFormat(string? timeFormat)
		{
			throw new NotSupportedException();
		}

		public Task<AppearanceSettings> GetAppearance()
		{
			throw new NotSupportedException();
		}

		public Task<AppearanceSettings> SetAppearance(string? themeMode, string? accentColor, string? fontFamily)
		{
			throw new NotSupportedException();
		}

		public Task<Guid> GetInstallationId()
		{
			throw new NotSupportedException();
		}

		public Task<byte[]> GetAdbDeviceIdKey()
		{
			throw new NotSupportedException();
		}

		public Task<LoggingSettings> GetLogging()
		{
			throw new NotSupportedException();
		}

		public Task<LoggingSettings> SetLogging(Application.Logging.LogEntryLevel? minimumLevel)
		{
			throw new NotSupportedException();
		}

		public Task<NetworkSettings> GetNetwork()
		{
			throw new NotSupportedException();
		}

		public Task<NetworkSettings> SetNetwork(
			int? publicPort,
			bool? tlsEnabled = null,
			string? tlsMode = null,
			int? tlsHttpsPort = null,
			bool? discoveryEnabled = null,
			bool? reverseProxyTrusted = null)
		{
			throw new NotSupportedException();
		}

		public Task<AdbSettings> GetAdb()
		{
			throw new NotSupportedException();
		}

		public Task<AdbSettings> SetAdb(
			bool? enabled,
			string? executablePath,
			bool? usbConnectionsEnabled,
			string? defaultDeviceSerial,
			bool? stopServerOnExit,
			bool allowPlugins)
		{
			throw new NotSupportedException();
		}

		public Task<NativeUsbSettings> GetNativeUsb()
		{
			throw new NotSupportedException();
		}

		public Task<NativeUsbSettings> SetNativeUsb(
			bool? enabled,
			IReadOnlyList<RememberedUsbDevice>? rememberedDevices)
		{
			throw new NotSupportedException();
		}

		public Task<DeveloperSettings> GetDeveloper()
		{
			throw new NotSupportedException();
		}

		public Task<DeveloperSettings> SetDeveloper(bool? enabled)
		{
			throw new NotSupportedException();
		}

		public Task<OnboardingSettings> GetOnboarding()
		{
			throw new NotSupportedException();
		}

		public Task<OnboardingSettings> SetOnboarding(bool? pending)
		{
			throw new NotSupportedException();
		}

		public Task<LockScreenSettings> GetLockScreen()
		{
			throw new NotSupportedException();
		}

		public Task<LockScreenSettings> SetLockScreen(bool? enabled)
		{
			throw new NotSupportedException();
		}

		public Task<BackupSettings> GetBackups()
		{
			throw new NotSupportedException();
		}

		public Task<BackupSettings> SetBackups(
			string? scheduleFrequency,
			string? scheduleTimeOfDay,
			string? scheduleDayOfWeek,
			int? scheduleDayOfMonth,
			string? retentionPolicy,
			int? retentionKeepLatest,
			bool? beforeHostUpdate,
			bool? beforePluginUpdate)
		{
			throw new NotSupportedException();
		}

		public Task<DateTimeOffset?> GetBackupScheduleLastRun()
		{
			throw new NotSupportedException();
		}

		public Task SetBackupScheduleLastRun(DateTimeOffset value)
		{
			throw new NotSupportedException();
		}

	}

	private static LocalizationCatalog PluginCatalog(string scope, IReadOnlyDictionary<string, string> entries)
	{
		return new LocalizationCatalog(scope,
			"en",
			new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
			{
				["en"] = entries
			});
	}

	[Test]
	public async Task
		The_response_includes_the_core_scope_and_a_registered_plugin_scope_resolved_for_the_active_culture()
	{
		var catalogs = new LocalizationCatalogRegistry();
		catalogs.Register(MacroDeckStrings.LocalizationCatalog);

		var pluginScope = LocalizationScope.ForPlugin("com.example.spotify");
		catalogs.Register(PluginCatalog(pluginScope,
			new Dictionary<string, string>(StringComparer.Ordinal) { ["Connect"] = "Verbunden" }));

		var handler = new GetLocalizationRequestMessageHandler(new FakeLocalizationPreferenceService(),
			catalogs,
			new LocalizationResolver(catalogs),
			new TimeFormatResolver(new FakeLocalizationPreferenceService(), new NoSystemHourCycle()));

		var response = await handler.Handle(new GetLocalizationRequest(), CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(response.Culture, Is.EqualTo("en"));
			Assert.That(response.FallbackCulture, Is.EqualTo(LocalizationDefaults.Culture));
			Assert.That(response.Translations, Contains.Key($"{LocalizationScope.MacroDeck}:Common.Save"));
			Assert.That(response.Translations[$"{LocalizationScope.MacroDeck}:Common.Save"], Is.EqualTo("Save"));
			Assert.That(response.Translations, Contains.Key($"{pluginScope}:Connect"));
			Assert.That(response.Translations[$"{pluginScope}:Connect"], Is.EqualTo("Verbunden"));
		});
	}

	[Test]
	public async Task A_key_only_one_plugin_has_does_not_leak_into_another_plugins_scope()
	{
		var catalogs = new LocalizationCatalogRegistry();
		catalogs.Register(MacroDeckStrings.LocalizationCatalog);

		var scopeA = LocalizationScope.ForPlugin("com.example.a");
		var scopeB = LocalizationScope.ForPlugin("com.example.b");

		catalogs.Register(PluginCatalog(scopeA,
			new Dictionary<string, string>(StringComparer.Ordinal) { ["OnlyA"] = "Only in A" }));
		catalogs.Register(PluginCatalog(scopeB,
			new Dictionary<string, string>(StringComparer.Ordinal) { ["OnlyB"] = "Only in B" }));

		var handler = new GetLocalizationRequestMessageHandler(new FakeLocalizationPreferenceService(),
			catalogs,
			new LocalizationResolver(catalogs),
			new TimeFormatResolver(new FakeLocalizationPreferenceService(), new NoSystemHourCycle()));

		var response = await handler.Handle(new GetLocalizationRequest(), CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(response.Translations, Contains.Key($"{scopeA}:OnlyA"));
			Assert.That(response.Translations, Contains.Key($"{scopeB}:OnlyB"));
			Assert.That(response.Translations, Does.Not.ContainKey($"{scopeB}:OnlyA"));
			Assert.That(response.Translations, Does.Not.ContainKey($"{scopeA}:OnlyB"));
		});
	}

	private static async Task<GetLocalizationResponse> Ask(
		FakeLocalizationPreferenceService preferences,
		string? culture)
	{
		var catalogs = new LocalizationCatalogRegistry();
		catalogs.Register(MacroDeckStrings.LocalizationCatalog);
		var handler = new GetLocalizationRequestMessageHandler(preferences,
			catalogs,
			new LocalizationResolver(catalogs),
			new TimeFormatResolver(preferences, new NoSystemHourCycle()));

		return await handler.Handle(new GetLocalizationRequest { Culture = culture }, CancellationToken.None);
	}

	private const string SaveKey = $"{LocalizationScope.MacroDeck}:Common.Save";

	[TestCase("es", "es")]
	[TestCase("es-AR", "es-AR")]
	[TestCase("en-US", "en-US")]
	[TestCase("EN", "EN")]
	public async Task A_valid_product_culture_in_the_request_is_used_for_that_response(string asked, string served)
	{
		var preferences = new FakeLocalizationPreferenceService { Culture = "en" };

		var response = await Ask(preferences, asked);

		var spanish = asked.StartsWith("es", StringComparison.OrdinalIgnoreCase);
		Assert.Multiple(() =>
		{
			Assert.That(response.Culture, Is.EqualTo(served));
			Assert.That(response.Translations[SaveKey],
				spanish ? Is.EqualTo("Guardar") : Is.EqualTo("Save"));
		});
	}

	[TestCase("de-DE")]
	[TestCase("zz-ZZ-garbage")]
	[TestCase("not a culture")]
	[TestCase("")]
	[TestCase("   ")]
	[TestCase(null)]
	public async Task An_invalid_missing_or_unsupported_culture_in_the_request_answers_with_the_hosts_own(string? asked)
	{
		var preferences = new FakeLocalizationPreferenceService { Culture = "es" };

		var response = await Ask(preferences, asked);

		Assert.Multiple(() =>
		{
			Assert.That(response.Culture, Is.EqualTo("es"));
			Assert.That(response.Translations[SaveKey], Is.EqualTo("Guardar"));
		});
	}

	[Test]
	public async Task A_culture_in_the_request_saves_nothing()
	{
		var preferences = new FakeLocalizationPreferenceService { Culture = "en" };

		await Ask(preferences, "es-AR");

		Assert.That(preferences.Saves, Is.Zero);
	}

	[TestCase("de-DE", AppPreferenceService.TimeFormat24H, HourCycles.H23, true)]
	[TestCase("en-US", AppPreferenceService.TimeFormat24H, HourCycles.H23, true)]
	[TestCase("ko-KR", AppPreferenceService.TimeFormat24H, HourCycles.H23, true)]
	[TestCase("es-ES", AppPreferenceService.TimeFormat24H, HourCycles.H23, false)]
	[TestCase("en-US", AppPreferenceService.TimeFormat12H, HourCycles.H12, false)]
	[TestCase("de-DE", AppPreferenceService.TimeFormat12H, HourCycles.H12, false)]
	[TestCase("ko-KR", AppPreferenceService.TimeFormat12H, HourCycles.H12, false)]
	[TestCase("de-DE", AppPreferenceService.TimeFormatSystem, HourCycles.H23, true)]
	public async Task The_hour_is_padded_exactly_where_the_users_time_format_writes_a_leading_zero(
		string culture,
		string timeFormat,
		string hourCycle,
		bool padded)
	{
		var preferences = new FakeLocalizationPreferenceService { Culture = culture, TimeFormat = timeFormat };
		var catalogs = new LocalizationCatalogRegistry();
		catalogs.Register(MacroDeckStrings.LocalizationCatalog);
		var handler = new GetLocalizationRequestMessageHandler(preferences,
			catalogs,
			new LocalizationResolver(catalogs),
			new TimeFormatResolver(preferences, new NoSystemHourCycle()));

		var response = await handler.Handle(new GetLocalizationRequest(), CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(response.HourCycle, Is.EqualTo(hourCycle));
			Assert.That(response.HourPadded, Is.EqualTo(padded));
		});
	}
}
