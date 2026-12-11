using System.Net;
using MacroDeck.Sdk.Actions;
using MacroDeckHost.Integrations.LunaticSonar;
using MacroDeckHost.Tests.UnitTests.Delegation;
using MacroDeckHost.Tests.UnitTests.TestSupport;
using Serilog;

namespace MacroDeckHost.Tests.UnitTests.LunaticSonar;

public class SetOutputActionTests
{
	private FakeSonarHandler _handler = null!;
	private FakeTimeProvider _time = null!;
	private string? _coreProps;
	private LunaticSonarIntegration _sonar = null!;

	[SetUp]
	public void SetUp()
	{
		_handler = new FakeSonarHandler();
		_time = new FakeTimeProvider();
		_coreProps = FakeSonarHandler.CoreProps;
		_sonar = new LunaticSonarIntegration(() => _coreProps, () => _handler, () => _handler, _time,
			new LoggerConfiguration().CreateLogger());
	}

	[TearDown]
	public async Task TearDown()
	{
		await _sonar.StopAsync();
		_sonar.Dispose();
		_handler.Dispose();
	}

	private IActionDefinition Action => _sonar.Actions.Single(a => a.Id == "set-output");

	private async Task StartAsync()
	{
		await _sonar.StartAsync(null);
		if (_sonar.CurrentCycle is { } cycle)
		{
			await cycle;
		}
	}

	private Task<ActionResult> Run(string? channel, string? device)
	{
		Dictionary<string, object> parameters = [];
		if (channel is not null)
		{
			parameters["channel"] = channel;
		}

		if (device is not null)
		{
			parameters["device"] = device;
		}

		return Action.CreateExecutor().ExecuteAsync(new ActionExecutionContext { Parameters = parameters });
	}

	private Task<DynamicOptionsResult> Options()
	{
		return ((IDynamicOptionsActionDefinition)Action).GetDynamicOptionsAsync(
			new DynamicOptionsContext { ParameterName = "device", CurrentParameters = new Dictionary<string, object?>() },
			CancellationToken.None);
	}

	[Test]
	public void Declares_one_action_with_a_fixed_channel_choice_and_a_dynamic_device_choice()
	{
		Assert.That(Action.Id, Is.EqualTo("set-output"));
		var channel = Action.Parameters.Single(p => p.Name == "channel");
		var device = Action.Parameters.Single(p => p.Name == "device");

		Assert.That(channel.Type, Is.EqualTo(ActionParameterType.Choice));
		Assert.That(channel.Options!.Select(o => o.Value), Is.EqualTo(new[] { "game", "chat", "media", "aux" }));
		Assert.That(device.Type, Is.EqualTo(ActionParameterType.DynamicChoice));
		Assert.That(device.DynamicOptions, Is.True);
	}

	[Test]
	public async Task Device_options_are_the_active_physical_outputs_by_id_and_friendly_name()
	{
		await StartAsync();

		var result = await Options();

		Assert.That(result.Options.Select(o => (o.Value, TestLocalization.Resolve(o.Label))), Is.EqualTo(new[]
		{
			(FakeSonarHandler.SpeakersId, "Speakers (Realtek)"),
			(FakeSonarHandler.HeadsetId, "Headset (Arctis)")
		}));
	}

	[Test]
	public async Task Device_options_are_empty_when_gg_is_not_installed()
	{
		_coreProps = null;
		await StartAsync();

		Assert.That((await Options()).Options, Is.Empty);
		Assert.That(_handler.Requests, Is.Empty);
	}

	[Test]
	public async Task Device_options_are_empty_when_sonar_does_not_answer()
	{
		_handler.Offline = true;
		await StartAsync();

		Assert.That((await Options()).Options, Is.Empty);
	}

	[Test]
	public async Task Runs_one_put_to_the_channel_with_the_encoded_device_id()
	{
		await StartAsync();
		_handler.Clear();

		var result = await Run("game", FakeSonarHandler.HeadsetId);

		Assert.That(result.Status, Is.EqualTo(ActionResultStatus.Succeeded));
		Assert.That(_handler.Requests, Is.EqualTo(new[]
		{
			"PUT " + FakeSonarHandler.WebBase +
			"classicRedirections/game/deviceId/%7B0.0.0.00000000%7D.%7Bbbbbbbbb-0000-0000-0000-000000000002%7D"
		}));
	}

	[Test]
	public async Task In_stream_mode_it_fails_with_a_clear_message_and_sends_nothing()
	{
		_handler.Mode = "\"stream\"";
		await StartAsync();
		_handler.Clear();

		var result = await Run("game", FakeSonarHandler.HeadsetId);

		Assert.That(result.Status, Is.EqualTo(ActionResultStatus.Failed));
		Assert.That(result.ErrorCode, Is.EqualTo(ActionErrorCodes.Unavailable));
		Assert.That(TestLocalization.Resolve(result.ErrorMessage), Does.Contain("classic").IgnoreCase);
		Assert.That(_handler.Puts, Is.Empty);
	}

	[Test]
	public async Task When_sonar_is_off_it_fails_telling_what_happened_and_sends_nothing()
	{
		_handler.Offline = true;
		await StartAsync();

		var result = await Run("aux", FakeSonarHandler.SpeakersId);

		Assert.That(result.Status, Is.EqualTo(ActionResultStatus.Failed));
		Assert.That(result.ErrorCode, Is.EqualTo(ActionErrorCodes.NotConnected));
		Assert.That(TestLocalization.Resolve(result.ErrorMessage), Is.Not.Empty);
		Assert.That(_handler.Puts, Is.Empty);
	}

	[Test]
	public async Task Without_gg_it_fails_as_not_connected()
	{
		_coreProps = null;
		await StartAsync();

		var result = await Run("aux", FakeSonarHandler.SpeakersId);

		Assert.That(result.ErrorCode, Is.EqualTo(ActionErrorCodes.NotConnected));
	}

	[TestCase(null, "x")]
	[TestCase("", "x")]
	[TestCase("mic", "x")]
	[TestCase("master", "x")]
	[TestCase("game", null)]
	[TestCase("game", "")]
	public async Task A_missing_or_unknown_parameter_fails_without_sending(string? channel, string? device)
	{
		await StartAsync();
		_handler.Clear();

		var result = await Run(channel, device);

		Assert.That(result.Status, Is.EqualTo(ActionResultStatus.Failed));
		Assert.That(result.ErrorCode, Is.EqualTo(ActionErrorCodes.InvalidParameter));
		Assert.That(_handler.Puts, Is.Empty);
	}

	[Test]
	public async Task When_sonar_rejects_the_put_it_fails_without_throwing()
	{
		await StartAsync();
		_handler.RedirectionStatus = HttpStatusCode.BadRequest;

		var result = await Run("chat", FakeSonarHandler.SpeakersId);

		Assert.That(result.Status, Is.EqualTo(ActionResultStatus.Failed));
		Assert.That(result.ErrorCode, Is.EqualTo(ActionErrorCodes.ProviderError));
		Assert.That(TestLocalization.Resolve(result.ErrorMessage), Is.Not.Empty);
	}
}
