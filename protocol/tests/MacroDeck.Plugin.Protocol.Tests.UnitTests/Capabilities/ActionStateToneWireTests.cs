using System.Text.Json;
using MacroDeck.Plugin.Protocol.Capabilities.Actions;
using MacroDeck.Plugin.Protocol.Serialization;

namespace MacroDeck.Plugin.Protocol.Tests.UnitTests.Capabilities;

[TestFixture]
public class ActionStateToneWireTests
{
	[Test]
	public void A_tone_round_trips()
	{
		var json = JsonSerializer.Serialize(new ActionStateAppearanceDto { BackgroundColor = "#c53030", Tone = "danger" },
			PluginProtocolJson.Options);

		var round = JsonSerializer.Deserialize<ActionStateAppearanceDto>(json, PluginProtocolJson.Options);

		Assert.That(round!.Tone, Is.EqualTo("danger"));
	}

	[Test]
	public void An_appearance_from_a_plugin_built_before_tones_reads_as_neutral()
	{
		var round = JsonSerializer.Deserialize<ActionStateAppearanceDto>("""{"backgroundColor":"#2f855a"}""",
			PluginProtocolJson.Options);

		Assert.Multiple(() =>
		{
			Assert.That(round!.Tone, Is.Null);
			Assert.That(round.BackgroundColor, Is.EqualTo("#2f855a"));
		});
	}

	[Test]
	public void A_neutral_appearance_writes_no_tone_key()
	{
		var json = JsonSerializer.Serialize(new ActionStateAppearanceDto { BackgroundColor = "#2f855a" },
			PluginProtocolJson.Options);

		Assert.That(json, Does.Not.Contain("tone"));
	}
}
