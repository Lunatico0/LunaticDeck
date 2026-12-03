using MacroDeck.Sdk.Variables;
using MacroDeckHost.Integrations.LunaticBattery.Protocol;
using MacroDeckHost.Integrations.LunaticBattery.Variables;

namespace MacroDeckHost.Tests.UnitTests.LunaticBattery;

[TestFixture]
internal sealed class BatteryVariablesTests
{
	[TestCase("razer-1", "razer_1")]
	[TestCase("Razer HID 0x1532/0x00AB", "razer_hid_0x1532_0x00ab")]
	[TestCase("__a--b__", "a_b")]
	[TestCase("123", "123")]
	[TestCase("bt:AA:BB:CC", "bt_aa_bb_cc")]
	public void Segment_KeepsLowercaseLettersAndDigits_AndJoinsTheRestWithOneUnderscore(string id, string segment)
	{
		Assert.That(BatteryVariables.Segment(id), Is.EqualTo(segment));
	}

	[TestCase("---")]
	[TestCase("ñú")]
	public void Segment_WithNothingLeft_UsesDeviceAndAHash(string id)
	{
		var segment = BatteryVariables.Segment(id);

		Assert.That(segment, Does.Match("^device_[0-9a-f]{8}$"));
		Assert.That(BatteryVariables.Segment(id), Is.EqualTo(segment), "stable");
	}

	[Test]
	public void Segment_TooLong_IsCutAndHashed_SoTheIdFitsSixtyFour()
	{
		var id = "usb-" + new string('x', 80);

		var segment = BatteryVariables.Segment(id);
		var name = BatteryVariables.PercentName(segment);

		Assert.Multiple(() =>
		{
			Assert.That(segment, Has.Length.EqualTo(40));
			Assert.That(segment, Does.Match("^usb_x+_[0-9a-f]{8}$"));
			Assert.That(VariableDefinitionId.FromName(name), Is.Not.Null.And.Length.LessThanOrEqualTo(64));
		});
	}

	[Test]
	public void Collisions_TheFirstIdInOrdinalOrderKeepsThePlainName()
	{
		var snapshot = BatteryReadings.Empty.Next(BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("razer_1", "B", 10),
			BatteryJson.Device("razer-1", "A", 20)))!);

		var names = BatteryVariables.Definitions(snapshot).Select(definition => definition.Name).OfType<string>().ToList();

		Assert.That(names, Has.Count.EqualTo(3));
		Assert.That(names, Does.Contain("lunatic_battery_razer_1_percent"));
		Assert.That(names.Count(name => name.StartsWith("lunatic_battery_razer_1_", StringComparison.Ordinal)
			&& name != "lunatic_battery_razer_1_percent"), Is.EqualTo(1));
		Assert.That(BatteryVariables.Read(snapshot, "lunatic-battery-razer-1-percent").Value, Is.EqualTo(20));
	}

	[Test]
	public void EveryDefinition_HasAValidId()
	{
		var snapshot = BatteryReadings.Empty.Next(BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("---", "A", 10),
			BatteryJson.Device("usb-" + new string('y', 90), "B", 20),
			BatteryJson.Device("Razer HID", "C", 30)))!);

		Assert.That(BatteryVariables.Definitions(snapshot).Select(definition => definition.ResolvedId),
			Has.None.Null);
	}
}
