using System.Text.Json;
using System.Text.RegularExpressions;
using MacroDeck.Sdk.Actions;
using MacroDeckHost.Application.Icons.Included;
using MacroDeckHost.Integrations.LunaticSonar;
using MacroDeckHost.Integrations.LunaticSonar.Actions;
using MacroDeckHost.Tests.UnitTests.Delegation;
using MacroDeckHost.Tests.UnitTests.TestSupport;
using Serilog;

namespace MacroDeckHost.Tests.UnitTests.LunaticSonar;

public partial class CycleOutputActionTests
{
	private const string Tv = "{0.0.0.00000000}.{ffffffff-0000-0000-0000-000000000006}";
	private static readonly string _speakers = FakeSonarHandler.SpeakersId;
	private static readonly string _headset = FakeSonarHandler.HeadsetId;
	private static readonly string _redirections = "GET " + FakeSonarHandler.WebBase + "classicRedirections";

	private FakeSonarHandler _handler = null!;
	private FakeTimeProvider _time = null!;
	private LunaticSonarIntegration _sonar = null!;

	[SetUp]
	public void SetUp()
	{
		_handler = new FakeSonarHandler();
		_time = new FakeTimeProvider();
		_sonar = new LunaticSonarIntegration(() => FakeSonarHandler.CoreProps, () => _handler, () => _handler, _time,
			new LoggerConfiguration().CreateLogger());
	}

	[TearDown]
	public async Task TearDown()
	{
		await _sonar.StopAsync();
		_sonar.Dispose();
		_handler.Dispose();
	}

	private IActionDefinition Action => _sonar.Actions.Single(a => a.Id == "cycle-output");

	private IStateProviderActionDefinition Provider => (IStateProviderActionDefinition)Action;

	private async Task StartAsync()
	{
		await _sonar.StartAsync(null);
		if (_sonar.CurrentCycle is { } cycle)
		{
			await cycle;
		}
	}

	// Three outputs Sonar lists in this order: speakers, headset, TV. A disabled one is not usable today.
	private static string Devices(bool tvPlugged = true)
	{
		static string Render(string name, string id, string state)
		{
			return "{\"friendlyName\":\"" + name + "\",\"id\":\"" + id +
				"\",\"dataFlow\":\"render\",\"role\":\"none\",\"isVad\":false,\"state\":\"" + state + "\",\"channels\":2}";
		}

		return "[" + Render("Speakers (Realtek)", _speakers, "active") + "," +
			Render("Headset (Arctis)", _headset, "active") + "," +
			Render("TV (HDMI)", Tv, tvPlugged ? "active" : "disabled") + "]";
	}

	private Task<ActionResult> Run(string? channel, params string[]? devices)
	{
		Dictionary<string, object> parameters = [];
		if (channel is not null)
		{
			parameters["channel"] = channel;
		}

		if (devices is not null)
		{
			parameters["devices"] = devices;
		}

		return Action.CreateExecutor().ExecuteAsync(new ActionExecutionContext { Parameters = parameters });
	}

	private Task<ActionStateSnapshot?> State(string channel, params string[] devices)
	{
		return Provider.GetActionStateAsync(
			new Dictionary<string, object?> { ["channel"] = channel, ["devices"] = devices },
			CancellationToken.None);
	}

	private static string IdOf(ActionStateSnapshot snapshot, string label)
	{
		return snapshot.States.Single(s => TestLocalization.Resolve(s.Label) == label).Id;
	}

	[Test]
	public void Declares_a_channel_choice_and_one_live_multi_select_and_provides_button_states()
	{
		var channel = Action.Parameters.Single(p => p.Name == "channel");
		var devices = Action.Parameters.Single(p => p.Name == "devices");

		Assert.That(Action.Id, Is.EqualTo("cycle-output"));
		Assert.That(Action, Is.InstanceOf<IStateProviderActionDefinition>());
		Assert.That(channel.Type, Is.EqualTo(ActionParameterType.Choice));
		Assert.That(channel.Options!.Select(o => o.Value), Is.EqualTo(new[] { "game", "chat", "media", "aux" }));
		Assert.That(devices.Type, Is.EqualTo(ActionParameterType.MultiSelect));
		Assert.That(devices.DynamicOptions, Is.True);
		Assert.That(devices.Required, Is.False);
		Assert.That(Action.Parameters, Has.Count.EqualTo(2));
	}

	[Test]
	public async Task The_checkboxes_are_the_active_physical_outputs_Sonar_lists_right_now()
	{
		_handler.AudioDevicesBody = Devices();
		await StartAsync();

		var result = await ((IDynamicOptionsActionDefinition)Action).GetDynamicOptionsAsync(
			new DynamicOptionsContext { ParameterName = "devices", CurrentParameters = new Dictionary<string, object?>() },
			CancellationToken.None);

		Assert.That(result.Options.Select(o => (o.Value, TestLocalization.Resolve(o.Label))), Is.EqualTo(new[]
		{
			(_speakers, "Speakers (Realtek)"), (_headset, "Headset (Arctis)"), (Tv, "TV (HDMI)")
		}));
	}

	[Test]
	public async Task Three_devices_rotate_and_the_last_goes_back_to_the_first()
	{
		_handler.AudioDevicesBody = Devices();
		await StartAsync();
		var seen = new List<string>();

		for (var i = 0; i < 4; i++)
		{
			var result = await Run("game", _speakers, _headset, Tv);
			Assert.That(result.Status, Is.EqualTo(ActionResultStatus.Succeeded));
			seen.Add(_handler.Current["game"]);
		}

		Assert.That(seen, Is.EqualTo(new[] { _headset, Tv, _speakers, _headset }));
	}

	[Test]
	public async Task Two_checked_devices_toggle_and_the_third_never_enters()
	{
		_handler.AudioDevicesBody = Devices();
		await StartAsync();
		var seen = new List<string>();

		for (var i = 0; i < 3; i++)
		{
			await Run("game", _speakers, Tv);
			seen.Add(_handler.Current["game"]);
		}

		Assert.That(seen, Is.EqualTo(new[] { Tv, _speakers, Tv }));
	}

	[Test]
	public async Task The_order_is_the_one_Sonar_lists_not_the_one_the_user_checked()
	{
		_handler.AudioDevicesBody = Devices();
		await StartAsync();

		await Run("game", Tv, _headset, _speakers);

		Assert.That(_handler.Current["game"], Is.EqualTo(_headset));
	}

	[Test]
	public async Task A_current_device_outside_the_checked_ones_goes_to_the_first_checked()
	{
		_handler.AudioDevicesBody = Devices();
		await StartAsync();

		await Run("game", Tv, _headset);

		Assert.That(_handler.Current["game"], Is.EqualTo(_headset));
	}

	[Test]
	public async Task An_unplugged_device_is_skipped_without_breaking_the_cycle()
	{
		_handler.AudioDevicesBody = Devices(tvPlugged: false);
		_handler.Current["game"] = _headset;
		await StartAsync();

		var result = await Run("game", _speakers, _headset, Tv);

		Assert.That(result.Status, Is.EqualTo(ActionResultStatus.Succeeded));
		Assert.That(_handler.Current["game"], Is.EqualTo(_speakers));
	}

	[Test]
	public async Task Nothing_checked_cycles_through_every_device_Sonar_lists()
	{
		_handler.AudioDevicesBody = Devices();
		await StartAsync();

		await Run("game");
		await Run("game", []);

		Assert.That(_handler.Current["game"], Is.EqualTo(Tv));
	}

	[Test]
	public async Task One_usable_device_fails_telling_what_happened_and_sends_nothing()
	{
		_handler.AudioDevicesBody = Devices(tvPlugged: false);
		await StartAsync();
		_handler.Clear();

		var checkedOne = await Run("game", _speakers);
		var otherUnplugged = await Run("game", _speakers, Tv);

		foreach (var result in new[] { checkedOne, otherUnplugged })
		{
			Assert.That(result.Status, Is.EqualTo(ActionResultStatus.Failed));
			Assert.That(result.ErrorCode, Is.EqualTo(ActionErrorCodes.Unavailable));
			Assert.That(TestLocalization.Resolve(result.ErrorMessage), Does.Contain("two").IgnoreCase);
		}

		Assert.That(_handler.Puts, Is.Empty);
	}

	[Test]
	public async Task Without_any_usable_device_it_fails_and_sends_nothing()
	{
		_handler.AudioDevicesBody = "[]";
		await StartAsync();
		_handler.Clear();

		var result = await Run("game");

		Assert.That(result.Status, Is.EqualTo(ActionResultStatus.Failed));
		Assert.That(_handler.Puts, Is.Empty);
	}

	[Test]
	public async Task Sonar_in_stream_mode_or_a_bad_channel_fails_without_sending()
	{
		_handler.AudioDevicesBody = Devices();
		_handler.Mode = "\"stream\"";
		await StartAsync();
		_handler.Clear();

		var stream = await Run("game", _speakers, _headset);
		var badChannel = await Run("mic", _speakers, _headset);

		Assert.That(stream.ErrorCode, Is.EqualTo(ActionErrorCodes.Unavailable));
		Assert.That(badChannel.ErrorCode, Is.EqualTo(ActionErrorCodes.InvalidParameter));
		Assert.That(_handler.Puts, Is.Empty);
	}

	[Test]
	public async Task Offline_it_fails_as_not_connected()
	{
		_handler.Offline = true;
		await StartAsync();

		var result = await Run("game", _speakers, _headset);

		Assert.That(result.ErrorCode, Is.EqualTo(ActionErrorCodes.NotConnected));
	}

	[Test]
	public async Task The_checked_devices_are_read_from_a_json_array_too()
	{
		_handler.AudioDevicesBody = Devices();
		await StartAsync();
		var json = JsonSerializer.SerializeToElement(new[] { _speakers, Tv });

		var result = await Action.CreateExecutor().ExecuteAsync(new ActionExecutionContext
		{
			Parameters = new Dictionary<string, object> { ["channel"] = "game", ["devices"] = json }
		});

		Assert.That(result.Status, Is.EqualTo(ActionResultStatus.Succeeded));
		Assert.That(_handler.Current["game"], Is.EqualTo(Tv));
	}

	[Test]
	public async Task The_button_has_one_state_per_checked_device_named_after_it()
	{
		_handler.AudioDevicesBody = Devices();
		await StartAsync();

		var snapshot = (await State("game", _speakers, _headset))!;

		var labels = snapshot.States.Select(s => TestLocalization.Resolve(s.Label)).ToList();
		Assert.That(labels.Take(2), Is.EqualTo(new[] { "Speakers (Realtek)", "Headset (Arctis)" }));
		Assert.That(snapshot.States.Count(s => s.Id != "unavailable"), Is.EqualTo(2));
	}

	[Test]
	public async Task The_active_state_is_the_device_the_channel_really_plays_on_even_if_changed_from_Sonar()
	{
		_handler.AudioDevicesBody = Devices();
		await StartAsync();
		var before = (await State("game", _speakers, _headset))!;

		_handler.Current["game"] = _headset;
		_time.Now += TimeSpan.FromSeconds(2);
		var after = (await State("game", _speakers, _headset))!;

		Assert.That(before.ActiveStateId, Is.EqualTo(IdOf(before, "Speakers (Realtek)")));
		Assert.That(after.ActiveStateId, Is.EqualTo(IdOf(after, "Headset (Arctis)")));
	}

	[Test]
	public async Task A_current_device_outside_the_checked_ones_leaves_no_state_active()
	{
		_handler.AudioDevicesBody = Devices();
		_handler.Current["game"] = Tv;
		await StartAsync();

		var snapshot = (await State("game", _speakers, _headset))!;

		Assert.That(snapshot.ActiveStateId, Is.Null);
	}

	[Test]
	public async Task State_ids_are_unique_kebab_case_and_do_not_change_when_the_selection_changes()
	{
		_handler.AudioDevicesBody = Devices();
		await StartAsync();

		var pair = (await State("game", _headset, _speakers))!;
		var all = (await State("game", _speakers, _headset, Tv))!;
		var withoutSelection = (await State("game"))!;

		foreach (var snapshot in new[] { pair, all, withoutSelection })
		{
			var ids = snapshot.States.Select(s => s.Id).ToList();
			Assert.That(ids, Is.Unique);
			Assert.That(ids, Has.All.Matches<string>(id => KebabCase().IsMatch(id)));
		}

		Assert.That(IdOf(pair, "Headset (Arctis)"), Is.EqualTo(IdOf(all, "Headset (Arctis)")));
		Assert.That(IdOf(pair, "Speakers (Realtek)"), Is.EqualTo(IdOf(withoutSelection, "Speakers (Realtek)")));
		Assert.That(withoutSelection.States.Count(s => s.Id != "unavailable"), Is.EqualTo(3));
	}

	[Test]
	public async Task An_unplugged_checked_device_keeps_its_state_and_name_but_is_not_in_the_cycle()
	{
		_handler.AudioDevicesBody = Devices();
		await StartAsync();
		var plugged = (await State("game", _speakers, _headset, Tv))!;

		_handler.AudioDevicesBody = Devices(tvPlugged: false);
		_time.Now += TimeSpan.FromMinutes(1);
		var unplugged = (await State("game", _speakers, _headset, Tv))!;
		_handler.Current["game"] = _headset;
		await Run("game", _speakers, _headset, Tv);

		Assert.That(unplugged.States.Select(s => s.Id), Is.EquivalentTo(plugged.States.Select(s => s.Id)));
		Assert.That(IdOf(unplugged, "TV (HDMI)"), Is.EqualTo(IdOf(plugged, "TV (HDMI)")));
		Assert.That(_handler.Current["game"], Is.EqualTo(_speakers));
	}

	[Test]
	public async Task An_unconfigured_instance_has_no_state()
	{
		_handler.AudioDevicesBody = Devices();
		await StartAsync();

		var noChannel = await Provider.GetActionStateAsync(new Dictionary<string, object?>(), CancellationToken.None);
		var badChannel = await State("mic", _speakers);

		Assert.That(noChannel, Is.Null);
		Assert.That(badChannel, Is.Null);
	}

	[Test]
	public async Task When_Sonar_is_off_the_states_stay_and_the_active_one_is_unavailable()
	{
		_handler.AudioDevicesBody = Devices();
		await StartAsync();
		_ = await State("game", _speakers, _headset);
		_handler.Offline = true;
		_time.Now += TimeSpan.FromMinutes(1);

		var snapshot = (await State("game", _speakers, _headset))!;

		Assert.That(snapshot.ActiveStateId, Is.EqualTo("unavailable"));
		Assert.That(snapshot.States.Select(s => TestLocalization.Resolve(s.Label)),
			Does.Contain("Speakers (Realtek)").And.Contain("Headset (Arctis)"));
	}

	[Test]
	public async Task Buttons_and_channels_share_one_redirections_read_per_second()
	{
		_handler.AudioDevicesBody = Devices();
		await StartAsync();
		_handler.Clear();

		_ = await State("game", _speakers, _headset);
		_ = await State("game", _speakers, _headset);
		_ = await State("chat", _speakers, _headset);
		var withinASecond = _handler.Count(_redirections);
		_time.Now += TimeSpan.FromSeconds(1);
		_ = await State("game", _speakers, _headset);

		Assert.That(withinASecond, Is.EqualTo(1));
		Assert.That(_handler.Count(_redirections), Is.EqualTo(2));
	}

	[Test]
	public async Task Nothing_is_read_from_Sonar_while_no_button_asks_for_a_state()
	{
		_handler.AudioDevicesBody = Devices();
		await StartAsync();

		Assert.That(_handler.Count(_redirections), Is.Zero);
		Assert.That(_handler.Count("GET " + FakeSonarHandler.WebBase + "audioDevices"), Is.Zero);
	}

	[Test]
	public async Task A_tap_shows_in_the_next_state_without_waiting_for_the_cache()
	{
		_handler.AudioDevicesBody = Devices();
		await StartAsync();
		var before = (await State("game", _speakers, _headset))!;

		await Run("game", _speakers, _headset);
		var after = (await State("game", _speakers, _headset))!;

		Assert.That(before.ActiveStateId, Is.EqualTo(IdOf(before, "Speakers (Realtek)")));
		Assert.That(after.ActiveStateId, Is.EqualTo(IdOf(after, "Headset (Arctis)")));
	}

	[TestCase("Headphones", "headphones")]
	[TestCase("Auriculares (Realtek)", "headphones")]
	[TestCase("Headset (Arctis)", "headset")]
	[TestCase("Speakers", "speaker")]
	[TestCase("Parlantes USB", "speaker")]
	[TestCase("Barra de sonido (Soundbar)", "speaker")]
	[TestCase("LG HDR 4K (HDMI)", "monitor")]
	[TestCase("DELL U2720Q (DisplayPort)", "monitor")]
	[TestCase("TV (HDMI)", "monitor")]
	[TestCase("Samsung TV", "tv")]
	[TestCase("Televisor del living", "tv")]
	[TestCase("Microphone", "mic")]
	[TestCase("Micrófono (USB)", "mic")]
	[TestCase("Bluetooth Earbuds", "bluetooth")]
	[TestCase("USB Audio Device", "usb")]
	[TestCase("Microsoft Teams Audio", "volume-2")]
	[TestCase("Dispositivo X", "volume-2")]
	[TestCase("", "volume-2")]
	[TestCase(null, "volume-2")]
	public void A_device_gets_an_icon_by_its_name(string? deviceName, string expected)
	{
		Assert.That(CycleOutputActionDefinition.IconNameFor(deviceName), Is.EqualTo(expected));
	}

	[Test]
	public void The_icon_ids_match_the_included_pack_and_name_icons_it_really_holds()
	{
		var names = new[] { "headphones", "headset", "speaker", "monitor", "tv", "mic", "bluetooth", "usb", "volume-2" };

		Assert.Multiple(() =>
		{
			Assert.That(IncludedIconPack.Names, Is.SupersetOf(names));
			foreach (var name in names)
			{
				Assert.That(CycleOutputActionDefinition.IconIdFor(name), Is.EqualTo(IncludedIconPack.IconId(name).ToString()),
					name);
			}
		});
	}

	[Test]
	public async Task Each_device_state_starts_with_the_icon_of_its_kind_and_unavailable_with_the_generic_one()
	{
		_handler.AudioDevicesBody = Devices();
		await StartAsync();

		var snapshot = (await State("game", _speakers, _headset, Tv, "{0.0.0.00000000}.{ffffffff-0000-0000-0000-00000000dead}"))!;

		string? IconOf(string label)
		{
			return snapshot.States.Single(s => TestLocalization.Resolve(s.Label) == label).DefaultAppearance?.IconId;
		}

		Assert.Multiple(() =>
		{
			Assert.That(IconOf("Speakers (Realtek)"), Is.EqualTo(IncludedIconPack.IconId("speaker").ToString()));
			Assert.That(IconOf("Headset (Arctis)"), Is.EqualTo(IncludedIconPack.IconId("headset").ToString()));
			Assert.That(IconOf("TV (HDMI)"), Is.EqualTo(IncludedIconPack.IconId("monitor").ToString()));
			Assert.That(IconOf("Device not found"), Is.EqualTo(IncludedIconPack.IconId("volume-2").ToString()));
			Assert.That(snapshot.States.Single(s => s.Id == "unavailable").DefaultAppearance?.IconId,
				Is.EqualTo(IncludedIconPack.IconId("volume-2").ToString()));
		});
	}

	[GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
	private static partial Regex KebabCase();
}
