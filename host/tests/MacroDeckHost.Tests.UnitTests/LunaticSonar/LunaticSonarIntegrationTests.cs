using MacroDeck.Sdk.Variables;
using MacroDeckHost.Integrations.LunaticSonar;
using MacroDeckHost.Integrations.LunaticSonar.Models;
using MacroDeckHost.Tests.UnitTests.Delegation;
using MacroDeckHost.Tests.UnitTests.System;
using MacroDeckHost.Tests.UnitTests.TestSupport;
using Serilog;
using Serilog.Events;

namespace MacroDeckHost.Tests.UnitTests.LunaticSonar;

public class LunaticSonarIntegrationTests
{
	private static readonly TimeSpan Poll = TimeSpan.FromSeconds(2);

	private static readonly string MasterId = SonarChannels.VariableId(SonarChannel.Master);
	private static readonly string MediaId = SonarChannels.VariableId(SonarChannel.Media);
	private static readonly string ChatId = SonarChannels.VariableId(SonarChannel.Chat);
	private static readonly string AuxId = SonarChannels.VariableId(SonarChannel.Aux);

	private readonly List<LogEvent> _warnings = [];
	private FakeSonarHandler _handler = null!;
	private FakeTimeProvider _time = null!;
	private RecordingVariableApi _api = null!;
	private string? _coreProps;
	private int _handlersCreated;
	private LunaticSonarIntegration _sonar = null!;

	[SetUp]
	public void SetUp()
	{
		_warnings.Clear();
		_handler = new FakeSonarHandler();
		_time = new FakeTimeProvider();
		_api = new RecordingVariableApi();
		_coreProps = FakeSonarHandler.CoreProps;
		_handlersCreated = 0;

		var logger = new LoggerConfiguration()
			.MinimumLevel.Verbose()
			.WriteTo.Sink(new DelegatingLogSink(e =>
			{
				if (e.Level == LogEventLevel.Warning)
				{
					lock (_warnings)
					{
						_warnings.Add(e);
					}
				}
			}))
			.CreateLogger();

		_sonar = new LunaticSonarIntegration(
			() => _coreProps,
			Handler,
			Handler,
			_time,
			logger);
	}

	[TearDown]
	public async Task TearDown()
	{
		await _sonar.StopAsync();
		_sonar.Dispose();
		_handler.Dispose();
	}

	private FakeSonarHandler Handler()
	{
		_handlersCreated++;
		return _handler;
	}

	private async Task StartAsync()
	{
		await _sonar.StartAsync(_api);
		await CycleAsync();
	}

	private async Task CycleAsync()
	{
		if (_sonar.CurrentCycle is { } cycle)
		{
			await cycle;
		}
	}

	private async Task TickAsync(TimeSpan delta)
	{
		_time.Advance(delta);
		await CycleAsync();
	}

	private async Task<object?> ValueOf(string id)
	{
		return (await _sonar.ReadAsync(id)).Value;
	}

	[Test]
	public void Declares_four_writable_percent_variables_with_fixed_names()
	{
		Assert.That(_sonar.Variables.Select(v => v.Name), Is.EqualTo(new[]
		{
			"sonar_master_volume_percent", "sonar_media_volume_percent", "sonar_chat_volume_percent",
			"sonar_aux_volume_percent"
		}));

		foreach (var variable in _sonar.Variables)
		{
			Assert.That(variable.CanWrite, Is.True, variable.Name);
			Assert.That(variable.Type, Is.EqualTo(VariableType.Numeric), variable.Name);
			Assert.That(variable.Unit, Is.EqualTo("%"), variable.Name);
			Assert.That(variable.DecimalPlaces, Is.Zero, variable.Name);
			Assert.That(variable.Materialization, Is.EqualTo(VariableMaterialization.Eager), variable.Name);
		}
	}

	[Test]
	public async Task Without_core_props_it_opens_no_connection_and_no_timer()
	{
		_coreProps = null;

		await StartAsync();

		Assert.That(_time.ActiveTimerCount, Is.Zero);
		Assert.That(_handlersCreated, Is.Zero);
		Assert.That(_handler.Requests, Is.Empty);
		Assert.That((await _sonar.ReadAsync(MasterId)).Value, Is.Null);
	}

	[Test]
	public async Task First_read_discovers_sonar_and_publishes_every_channel()
	{
		await StartAsync();

		Assert.That(_handler.Requests, Is.EqualTo(new[]
		{
			"GET " + FakeSonarHandler.GgBase + "subApps",
			"GET " + FakeSonarHandler.WebBase + "mode/",
			"GET " + FakeSonarHandler.WebBase + "volumeSettings/classic"
		}));
		Assert.That(await ValueOf(MasterId), Is.EqualTo(70));
		Assert.That(await ValueOf(MediaId), Is.EqualTo(50));
		Assert.That(await ValueOf(ChatId), Is.EqualTo(30));
		Assert.That(await ValueOf(AuxId), Is.EqualTo(10));
		Assert.That(_api.DefinitionRefreshes, Is.EquivalentTo(new[] { MasterId, MediaId, ChatId, AuxId }));
	}

	[Test]
	public async Task Reading_gives_the_percent_range()
	{
		await StartAsync();

		var reading = await _sonar.ReadAsync(MediaId);

		Assert.That((reading.Min, reading.Max, reading.Step), Is.EqualTo(((double?)0, (double?)100, (double?)1)));
	}

	[Test]
	public async Task Polls_every_two_seconds_with_two_light_requests()
	{
		await StartAsync();
		_handler.Clear();

		Assert.That(_time.ActiveDueTimes, Is.EqualTo(new[] { _time.Now + Poll }));

		await TickAsync(Poll);

		Assert.That(_handler.Requests, Is.EqualTo(new[]
		{
			"GET " + FakeSonarHandler.WebBase + "mode/",
			"GET " + FakeSonarHandler.WebBase + "volumeSettings/classic"
		}));
		Assert.That(_time.ActiveDueTimes, Is.EqualTo(new[] { _time.Now + Poll }));
	}

	[Test]
	public async Task Publishes_only_the_channels_that_changed()
	{
		await StartAsync();
		_api.ClearRequests();

		await TickAsync(Poll);
		Assert.That(_api.DefinitionRefreshes, Is.Empty);

		_handler.Media = 0.55;
		await TickAsync(Poll);

		Assert.That(_api.DefinitionRefreshes, Is.EqualTo(new[] { MediaId }));
		Assert.That(await ValueOf(MediaId), Is.EqualTo(55));
	}

	[Test]
	public async Task When_sonar_stops_answering_it_backs_off_up_to_a_minute_and_keeps_the_last_values()
	{
		await StartAsync();
		_handler.Offline = true;

		var expected = new[] { 2, 4, 8, 16, 32, 60, 60 };
		var delay = Poll;
		foreach (var seconds in expected)
		{
			await TickAsync(delay);
			delay = TimeSpan.FromSeconds(seconds);
			Assert.That(_time.ActiveDueTimes, Is.EqualTo(new[] { _time.Now + delay }), $"after {seconds}");
		}

		Assert.That(await ValueOf(MasterId), Is.EqualTo(70));
	}

	[Test]
	public async Task After_a_failure_it_rediscovers_the_web_server()
	{
		await StartAsync();
		_handler.Offline = true;
		await TickAsync(Poll);

		_handler.Offline = false;
		_handler.Clear();
		await TickAsync(TimeSpan.FromSeconds(2));

		Assert.That(_handler.Requests[0], Is.EqualTo("GET " + FakeSonarHandler.GgBase + "subApps"));
		Assert.That(_time.ActiveDueTimes, Is.EqualTo(new[] { _time.Now + Poll }));
	}

	[Test]
	public async Task A_core_props_address_off_loopback_is_never_called()
	{
		_coreProps = """{"ggEncryptedAddress":"10.0.0.7:6327"}""";

		await StartAsync();

		Assert.That(_handler.Requests, Is.Empty);
	}

	[Test]
	public async Task A_web_server_off_loopback_is_never_called()
	{
		_handler.SubAppsBody = FakeSonarHandler.SubApps.Replace("127.0.0.1:63769", "10.0.0.7:63769",
			StringComparison.Ordinal);

		await StartAsync();

		Assert.That(_handler.Requests, Is.EqualTo(new[] { "GET " + FakeSonarHandler.GgBase + "subApps" }));
	}

	[Test]
	public async Task Writing_a_channel_puts_its_level_and_answers_applied()
	{
		await StartAsync();
		_handler.Clear();

		var result = await _sonar.SetValueAsync(ChatId, 35);
		await _sonar.WhenWritesIdleAsync();

		Assert.That(result.Status, Is.EqualTo(VariableWriteStatus.Applied));
		Assert.That(_handler.Puts, Is.EqualTo(new[]
		{
			"PUT " + FakeSonarHandler.WebBase + "volumeSettings/classic/chatRender/Volume/0.35"
		}));
		Assert.That(await ValueOf(ChatId), Is.EqualTo(35));
	}

	[Test]
	public async Task Fast_writes_are_coalesced_and_the_final_value_is_sent()
	{
		await StartAsync();
		_handler.Clear();

		await _sonar.SetValueAsync(MasterId, 10);
		await _sonar.SetValueAsync(MasterId, 20);
		await _sonar.SetValueAsync(MasterId, 30);
		_time.Advance(TimeSpan.FromMilliseconds(50));
		await _sonar.WhenWritesIdleAsync();

		Assert.That(_handler.Puts, Is.EqualTo(new[]
		{
			"PUT " + FakeSonarHandler.WebBase + "volumeSettings/classic/master/Volume/0.1",
			"PUT " + FakeSonarHandler.WebBase + "volumeSettings/classic/master/Volume/0.3"
		}));
	}

	[Test]
	public async Task Bad_values_and_unknown_ids_are_rejected_without_a_request()
	{
		await StartAsync();
		_handler.Clear();

		var bad = await _sonar.SetValueAsync(MediaId, "loud");
		var unknown = await _sonar.SetValueAsync("sonar-game-volume-percent", 50);
		await _sonar.WhenWritesIdleAsync();

		Assert.That(bad.Status, Is.EqualTo(VariableWriteStatus.InvalidValue));
		Assert.That(unknown.Status, Is.EqualTo(VariableWriteStatus.NotFound));
		Assert.That(_handler.Puts, Is.Empty);
	}

	[Test]
	public async Task Writing_before_sonar_answers_is_unavailable()
	{
		_handler.Offline = true;
		await StartAsync();

		var result = await _sonar.SetValueAsync(MediaId, 40);

		Assert.That(result.Status, Is.EqualTo(VariableWriteStatus.Unavailable));
		Assert.That(_handler.Puts, Is.Empty);
	}

	[Test]
	public async Task Stream_mode_never_writes_keeps_values_and_warns_once()
	{
		await StartAsync();
		_handler.Mode = "\"stream\"";
		_handler.Media = 0.9;

		await TickAsync(Poll);
		await TickAsync(Poll);
		var first = await _sonar.SetValueAsync(MediaId, 20);
		var second = await _sonar.SetValueAsync(MasterId, 20);
		await _sonar.WhenWritesIdleAsync();

		Assert.That(first.Status, Is.EqualTo(VariableWriteStatus.Unavailable));
		Assert.That(second.Status, Is.EqualTo(VariableWriteStatus.Unavailable));
		Assert.That(_handler.Puts, Is.Empty);
		Assert.That(_handler.Requests, Has.None.Contains("/stream"));
		Assert.That(await ValueOf(MediaId), Is.EqualTo(50));
		Assert.That(_warnings, Has.Count.EqualTo(1));
	}

	[Test]
	public async Task Stop_cancels_the_poll_timer()
	{
		await StartAsync();

		await _sonar.StopAsync();

		Assert.That(_time.ActiveTimerCount, Is.Zero);
	}
}
