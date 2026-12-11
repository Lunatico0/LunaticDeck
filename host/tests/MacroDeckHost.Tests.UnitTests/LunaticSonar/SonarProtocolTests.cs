using MacroDeckHost.Integrations.LunaticSonar.Models;
using MacroDeckHost.Integrations.LunaticSonar.Protocol;

namespace MacroDeckHost.Tests.UnitTests.LunaticSonar;

public class SonarProtocolTests
{
	[Test]
	public void CoreProps_gives_the_encrypted_gg_address()
	{
		Assert.That(SonarProtocol.ParseCorePropsAddress(FakeSonarHandler.CoreProps), Is.EqualTo("127.0.0.1:6327"));
	}

	[TestCase("""{"address":"127.0.0.1:6327"}""")]
	[TestCase("""{"ggEncryptedAddress":42}""")]
	[TestCase("not json")]
	[TestCase("")]
	public void CoreProps_without_a_usable_address_gives_null(string json)
	{
		Assert.That(SonarProtocol.ParseCorePropsAddress(json), Is.Null);
	}

	[Test]
	public void Gg_base_uri_is_https_on_loopback()
	{
		Assert.That(SonarProtocol.ToGgBaseUri("127.0.0.1:6327")?.AbsoluteUri, Is.EqualTo(FakeSonarHandler.GgBase));
		Assert.That(SonarProtocol.ToGgBaseUri("[::1]:6327")?.AbsoluteUri, Is.EqualTo("https://[::1]:6327/"));
	}

	[TestCase("192.168.0.10:6327")]
	[TestCase("example.com:6327")]
	[TestCase("localhost:6327")]
	[TestCase("127.0.0.1")]
	[TestCase("127.0.0.1:notaport")]
	[TestCase("")]
	[TestCase(null)]
	public void Gg_base_uri_rejects_anything_but_a_loopback_address_with_port(string? address)
	{
		Assert.That(SonarProtocol.ToGgBaseUri(address), Is.Null);
	}

	[Test]
	public void SubApps_gives_the_sonar_web_server_when_it_is_running()
	{
		Assert.That(SonarProtocol.ParseSubAppsWebServer(FakeSonarHandler.SubApps)?.AbsoluteUri,
			Is.EqualTo(FakeSonarHandler.WebBase));
	}

	[TestCase("isEnabled")]
	[TestCase("isReady")]
	[TestCase("isRunning")]
	public void SubApps_ignores_sonar_when_it_is_not_fully_up(string flag)
	{
		var json = FakeSonarHandler.SubApps.Replace($"\"{flag}\":true", $"\"{flag}\":false", StringComparison.Ordinal);

		Assert.That(SonarProtocol.ParseSubAppsWebServer(json), Is.Null);
	}

	[TestCase("""{"subApps":{}}""")]
	[TestCase("""{"subApps":{"sonar":{"isEnabled":true,"isReady":true,"isRunning":true}}}""")]
	[TestCase("[]")]
	[TestCase("oops")]
	public void SubApps_without_sonar_gives_null(string json)
	{
		Assert.That(SonarProtocol.ParseSubAppsWebServer(json), Is.Null);
	}

	[Test]
	public void SubApps_rejects_a_web_server_that_is_not_loopback()
	{
		var json = FakeSonarHandler.SubApps.Replace("http://127.0.0.1:63769", "http://10.0.0.5:63769",
			StringComparison.Ordinal);

		Assert.That(SonarProtocol.ParseSubAppsWebServer(json), Is.Null);
	}

	[TestCase("http://127.0.0.1:63769", "http://127.0.0.1:63769/")]
	[TestCase("https://127.0.0.1:63769/", "https://127.0.0.1:63769/")]
	[TestCase("http://[::1]:63769", "http://[::1]:63769/")]
	public void Web_server_accepts_http_or_https_on_loopback(string address, string expected)
	{
		Assert.That(SonarProtocol.ToWebServerUri(address)?.AbsoluteUri, Is.EqualTo(expected));
	}

	[TestCase("http://10.0.0.5:63769")]
	[TestCase("http://localhost:63769")]
	[TestCase("http://evil.example:63769")]
	[TestCase("ftp://127.0.0.1:63769")]
	[TestCase("file:///C:/Windows")]
	[TestCase("127.0.0.1:63769")]
	[TestCase("")]
	[TestCase(null)]
	public void Web_server_rejects_everything_else(string? address)
	{
		Assert.That(SonarProtocol.ToWebServerUri(address), Is.Null);
	}

	[TestCase("127.0.0.1", true)]
	[TestCase("::1", true)]
	[TestCase("[::1]", true)]
	[TestCase("127.0.0.2", false)]
	[TestCase("localhost", false)]
	[TestCase("0.0.0.0", false)]
	[TestCase("", false)]
	[TestCase(null, false)]
	public void Loopback_is_only_the_two_literal_addresses(string? host, bool expected)
	{
		Assert.That(SonarProtocol.IsLoopbackHost(host), Is.EqualTo(expected));
	}

	[TestCase("\"classic\"", "Classic")]
	[TestCase("\"stream\"", "Stream")]
	[TestCase("\"Stream\"", "Stream")]
	public void Mode_parses_the_json_string(string json, string expected)
	{
		Assert.That(SonarProtocol.ParseMode(json)?.ToString(), Is.EqualTo(expected));
	}

	[TestCase("\"other\"")]
	[TestCase("classic")]
	[TestCase("{}")]
	public void Mode_unknown_gives_null(string json)
	{
		Assert.That(SonarProtocol.ParseMode(json), Is.Null);
	}

	[Test]
	public void Classic_volumes_read_master_and_the_three_devices()
	{
		var volumes = SonarProtocol.ParseClassicVolumes(new FakeSonarHandler().VolumeSettings());

		Assert.That(volumes, Is.EqualTo(new SonarVolumes(0.7, 0.5, 0.3, 0.1)));
	}

	[Test]
	public void Classic_volumes_leave_missing_channels_empty()
	{
		var volumes = SonarProtocol.ParseClassicVolumes("""{"masters":{"classic":{"volume":0.4}},"devices":{}}""");

		Assert.That(volumes, Is.EqualTo(new SonarVolumes(0.4, null, null, null)));
	}

	[Test]
	public void Classic_volumes_ignore_a_master_volume_outside_the_classic_block()
	{
		var volumes = SonarProtocol.ParseClassicVolumes("""{"masters":{"volume":0.4,"stream":{}},"devices":{}}""");

		Assert.That(volumes, Is.EqualTo(new SonarVolumes(null, null, null, null)));
	}

	[Test]
	public void Classic_volumes_from_bad_json_give_null()
	{
		Assert.That(SonarProtocol.ParseClassicVolumes("nope"), Is.Null);
	}

	[Test]
	public void Volume_write_uri_uses_the_channel_route_and_an_invariant_level()
	{
		var web = new Uri(FakeSonarHandler.WebBase);

		Assert.That(SonarProtocol.VolumeWriteUri(web, SonarChannel.Chat, 0.35).AbsoluteUri,
			Is.EqualTo(FakeSonarHandler.WebBase + "volumeSettings/classic/chatRender/Volume/0.35"));
		Assert.That(SonarProtocol.VolumeWriteUri(web, SonarChannel.Master, 1).AbsoluteUri,
			Is.EqualTo(FakeSonarHandler.WebBase + "volumeSettings/classic/master/Volume/1"));
	}

	[Test]
	public void Redirection_write_uri_encodes_the_device_id_so_braces_never_reach_the_path_raw()
	{
		var web = new Uri(FakeSonarHandler.WebBase);

		var uri = SonarProtocol.RedirectionWriteUri(web, "aux", "{0.0.0.00000000}.{cf1f12f5-8216-49ea-a8fc-7219925d9a01}");

		Assert.That(uri.AbsoluteUri, Is.EqualTo(FakeSonarHandler.WebBase +
			"classicRedirections/aux/deviceId/%7B0.0.0.00000000%7D.%7Bcf1f12f5-8216-49ea-a8fc-7219925d9a01%7D"));
	}

	[Test]
	public void Redirection_write_uri_keeps_a_hostile_device_id_inside_one_path_segment()
	{
		var web = new Uri(FakeSonarHandler.WebBase);

		var uri = SonarProtocol.RedirectionWriteUri(web, "game", "a/../b?x=1#y");

		Assert.That(uri.AbsoluteUri, Is.EqualTo(FakeSonarHandler.WebBase + "classicRedirections/game/deviceId/a%2F..%2Fb%3Fx%3D1%23y"));
		Assert.That(uri.Host, Is.EqualTo("127.0.0.1"));
	}

	[Test]
	public void Audio_devices_keep_only_active_physical_outputs()
	{
		var devices = SonarProtocol.ParseOutputDevices(FakeSonarHandler.AudioDevices);

		Assert.That(devices, Is.EqualTo(new[]
		{
			new SonarOutputDevice(FakeSonarHandler.SpeakersId, "Speakers (Realtek)"),
			new SonarOutputDevice(FakeSonarHandler.HeadsetId, "Headset (Arctis)")
		}));
	}

	[TestCase("not json")]
	[TestCase("")]
	[TestCase("{}")]
	[TestCase("""[{"friendlyName":"x","dataFlow":"render","isVad":false,"state":"active"}]""")]
	public void Audio_devices_from_bad_or_incomplete_json_give_no_devices(string json)
	{
		Assert.That(SonarProtocol.ParseOutputDevices(json), Is.Empty);
	}

	[Test]
	public void An_output_without_a_friendly_name_is_labelled_with_its_id()
	{
		var devices = SonarProtocol.ParseOutputDevices(
			"""[{"id":"x","dataFlow":"render","isVad":false,"state":"active"}]""");

		Assert.That(devices, Is.EqualTo(new[] { new SonarOutputDevice("x", "x") }));
	}

	[Test]
	public void Output_channels_are_game_chat_media_and_aux_never_the_mic()
	{
		Assert.That(SonarOutputChannels.Ids, Is.EqualTo(new[] { "game", "chat", "media", "aux" }));
		Assert.That(SonarOutputChannels.IsKnown("mic"), Is.False);
		Assert.That(SonarOutputChannels.IsKnown("game"), Is.True);
	}
}
