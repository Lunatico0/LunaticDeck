using MacroDeckHost.Integrations.LunaticBattery.Models;
using MacroDeckHost.Integrations.LunaticBattery.Protocol;

namespace MacroDeckHost.Tests.UnitTests.LunaticBattery;

[TestFixture]
internal sealed class BatteryProtocolTests
{
	[Test]
	public void Snapshot_ReadsEveryField()
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("razer-1", "Mouse", 82, "Mouse", "High", 7, "Discharging", pinned: true),
			BatteryJson.Device("xinput-0", "Pad", null, "Gamepad", "Charging", 0, "Charging", hidden: true)));

		Assert.That(snapshot, Is.Not.Null);
		Assert.That(snapshot!.IsOpen, Is.True);
		Assert.That(snapshot.Devices, Has.Count.EqualTo(2));
		var mouse = snapshot.Devices[0];
		var pad = snapshot.Devices[1];
		Assert.Multiple(() =>
		{
			Assert.That(mouse, Is.EqualTo(new LunaticBatteryDevice("razer-1", "Mouse", DeviceKind.Mouse, 82,
				DeviceCharge.Discharging, DeviceLevel.High, 7, 20, true, false,
				new DateTimeOffset(2026, 11, 28, 15, 40, 12, TimeSpan.Zero))));
			Assert.That(pad.Kind, Is.EqualTo(DeviceKind.Gamepad));
			Assert.That(pad.Percent, Is.Null);
			Assert.That(pad.Level, Is.EqualTo(DeviceLevel.Charging));
			Assert.That(pad.Charge, Is.EqualTo(DeviceCharge.Charging));
			Assert.That(pad.Hidden, Is.True);
		});
	}

	[TestCase("{\"type\":\"snapshot\",\"version\":2,\"devices\":[]}")]
	[TestCase("{\"type\":\"snapshot\",\"devices\":[]}")]
	public void UnknownOrMissingVersion_IsIgnored(string line)
	{
		Assert.That(BatteryProtocol.Parse(line), Is.Null);
	}

	[TestCase("{\"type\":\"hello\",\"version\":1}")]
	[TestCase("{\"type\":\"settings\",\"version\":1,\"devices\":[]}")]
	[TestCase("{\"version\":1,\"devices\":[]}")]
	[TestCase("not json")]
	[TestCase("[1,2]")]
	[TestCase("")]
	public void UnknownTypeOrGarbage_IsIgnored(string line)
	{
		Assert.That(BatteryProtocol.Parse(line), Is.Null);
	}

	[Test]
	public void MissingDevices_IsIgnored()
	{
		Assert.That(BatteryProtocol.Parse("{\"type\":\"snapshot\",\"version\":1}"), Is.Null);
	}

	[Test]
	public void DeviceWithoutIdOrName_IsDropped_TheRestIsKept()
	{
		var snapshot = BatteryProtocol.Parse(
			"{\"type\":\"snapshot\",\"version\":1,\"devices\":["
			+ "{\"displayName\":\"No id\",\"percent\":10},"
			+ "{\"id\":\"no-name\",\"percent\":10},"
			+ "{\"id\":\"ok\",\"displayName\":\"Ok\"},"
			+ "42]}");

		Assert.That(snapshot, Is.Not.Null);
		Assert.That(snapshot!.Devices.Select(device => device.Id), Is.EqualTo(new[] { "ok" }));
	}

	[Test]
	public void MissingFields_FallBackToSafeValues()
	{
		var device = BatteryProtocol.Parse(
			"{\"type\":\"snapshot\",\"version\":1,\"devices\":[{\"id\":\"ok\",\"displayName\":\"Ok\"}]}")!.Devices[0];

		Assert.Multiple(() =>
		{
			Assert.That(device.Kind, Is.EqualTo(DeviceKind.Other));
			Assert.That(device.Percent, Is.Null);
			Assert.That(device.Charge, Is.EqualTo(DeviceCharge.Unknown));
			Assert.That(device.Level, Is.EqualTo(DeviceLevel.Unknown));
			Assert.That(device.LitSegments, Is.Zero);
			Assert.That(device.LowThreshold, Is.Null);
			Assert.That(device.Pinned, Is.False);
			Assert.That(device.Hidden, Is.False);
		});
	}

	[Test]
	public void UnknownEnumValues_FallBack_AndSegmentsAreClamped()
	{
		var device = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("a", "A", 50, kind: "Toaster", level: "Purple", lit: 12, charge: "Sideways")))!.Devices[0];

		Assert.Multiple(() =>
		{
			Assert.That(device.Kind, Is.EqualTo(DeviceKind.Other));
			Assert.That(device.Level, Is.EqualTo(DeviceLevel.Unknown));
			Assert.That(device.Charge, Is.EqualTo(DeviceCharge.Unknown));
			Assert.That(device.LitSegments, Is.EqualTo(8));
		});
	}

	[Test]
	public void OutOfRangePercent_IsTreatedAsUnknown()
	{
		var device = BatteryProtocol.Parse(BatteryJson.Snapshot(BatteryJson.Device("a", "A", 140)))!.Devices[0];

		Assert.That(device.Percent, Is.Null);
	}

	[Test]
	public void DuplicateIds_KeepTheFirst()
	{
		var snapshot = BatteryProtocol.Parse(BatteryJson.Snapshot(
			BatteryJson.Device("a", "First", 10),
			BatteryJson.Device("a", "Second", 20)))!;

		Assert.That(snapshot.Devices.Select(device => device.DisplayName), Is.EqualTo(new[] { "First" }));
	}

	[Test]
	public void Backoff_Grows5To60_ThenStays()
	{
		var waits = Enumerable.Range(1, 7).Select(failures => BatteryBackoff.Delay(failures).TotalSeconds);

		Assert.That(waits, Is.EqualTo(new double[] { 5, 10, 20, 40, 60, 60, 60 }));
	}
}
