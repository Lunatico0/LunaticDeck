using System.IO.Pipes;
using System.Text;
using MacroDeck.Sdk.Batteries;
using MacroDeck.Sdk.Variables;
using MacroDeckHost.Integrations.LunaticBattery;
using MacroDeckHost.Integrations.LunaticBattery.Protocol;
using MacroDeckHost.Integrations.LunaticBattery.Providers;
using MacroDeckHost.Integrations.LunaticBattery.Variables;
using MacroDeckHost.Tests.UnitTests.Adb;
using MacroDeckHost.Tests.UnitTests.Delegation;
using MacroDeckHost.Tests.UnitTests.System;
using RecordingVariableApi = MacroDeckHost.Tests.UnitTests.System.RecordingVariableApi;

namespace MacroDeckHost.Tests.UnitTests.LunaticBattery;

public class LunaticBatteryIntegrationTests
{
	// Never the real "lunatic-battery": Lunatic Battery may be running on this machine.
	private readonly string _pipeName = "lunatic-battery-test-" + Guid.NewGuid().ToString("N");

	private FakeBatteryPipe _pipe = null!;
	private FakeTimeProvider _time = null!;
	private RecordingVariableApi _api = null!;
	private LunaticBatteryIntegration _battery = null!;

	private static readonly string Mouse = BatteryJson.Device("razer-1", "Mouse", 82);
	private static readonly string Keys = BatteryJson.Device("steel-2", "Keys", 35, "Keyboard", "Medium", 3);

	[SetUp]
	public void SetUp()
	{
		_pipe = new FakeBatteryPipe();
		_time = new FakeTimeProvider();
		_api = new RecordingVariableApi();
		_battery = new LunaticBatteryIntegration(_pipeName, _pipe.OpenAsync, _time);
	}

	[TearDown]
	public async Task TearDown()
	{
		await _battery.StopAsync();
		_battery.Dispose();
	}

	[Test]
	public async Task Start_OpensTheInjectedPipe_WritesNothing_AndTakesTheSnapshot()
	{
		await ConnectAsync(BatteryJson.Snapshot(Mouse, Keys));

		Assert.Multiple(() =>
		{
			Assert.That(_pipe.Names, Is.EqualTo(new[] { _pipeName }));
			Assert.That(_pipe.Last!.Written, Is.Empty);
			Assert.That(_battery.Current.IsOpen, Is.True);
			Assert.That(_battery.Current.Devices.Select(device => device.Id), Is.EqualTo(new[] { "razer-1", "steel-2" }));
		});
	}

	[Test]
	public async Task EverySnapshot_ReplacesTheWholeList()
	{
		await ConnectAsync(BatteryJson.Snapshot(Mouse, Keys));

		_pipe.Last!.Push(BatteryJson.Snapshot(Keys));

		await Eventually(() => _battery.Current.Devices.Count == 1);
		Assert.That(_battery.Current.Devices[0].Id, Is.EqualTo("steel-2"));
	}

	[Test]
	public async Task UnknownLines_AreIgnored_AndTheConnectionStays()
	{
		await ConnectAsync(BatteryJson.Snapshot(Mouse));

		_pipe.Last!.Push("{\"type\":\"settings\",\"version\":1}");
		_pipe.Last.Push("{\"type\":\"snapshot\",\"version\":9,\"devices\":[]}");
		_pipe.Last.Push("garbage");
		_pipe.Last.Push(BatteryJson.Snapshot(Mouse, Keys));

		await Eventually(() => _battery.Current.Devices.Count == 2);
		Assert.That(_pipe.Opened, Has.Count.EqualTo(1));
	}

	// A real snapshot is under 2 KiB. A line that grows past 64 KiB with no line break ends the connection before
	// the host holds more of it: nothing from it is published and the client connects again after the usual wait.
	[Test]
	public async Task ALineLongerThan64KiB_CutsTheConnection_PublishesNothing_AndReconnects()
	{
		await _battery.StartAsync(_api);
		await Eventually(() => _pipe.Last is not null);
		var first = _pipe.Last!;

		first.PushRaw(new string(' ', 64 * 1024) + BatteryJson.Snapshot(Mouse));

		await Eventually(() => first.IsDisposed);
		await Eventually(() => _time.ActiveDueTimes.SequenceEqual([_time.Now + TimeSpan.FromSeconds(5)]));
		Assert.Multiple(() =>
		{
			Assert.That(_battery.Current.IsOpen, Is.False);
			Assert.That(_battery.Current.Devices, Is.Empty);
			Assert.That(_api.DeclarationChanges, Is.Zero);
			Assert.That(_pipe.Opened, Has.Count.EqualTo(1));
		});

		_time.Advance(TimeSpan.FromSeconds(5));
		await Eventually(() => _pipe.Opened.Count == 2);
		_pipe.Last!.Push(BatteryJson.Snapshot(Mouse));

		await Eventually(() => _battery.Current.IsOpen);
		Assert.That(_battery.Current.Devices.Select(device => device.Id), Is.EqualTo(new[] { "razer-1" }));
	}

	[Test]
	public async Task WhileConnected_NoTimerRuns_AndOnlyOneReadIsPending()
	{
		await ConnectAsync(BatteryJson.Snapshot(Mouse));
		await Eventually(() => _pipe.Last!.PendingReads == 1);

		_time.Advance(TimeSpan.FromMinutes(10));
		await Task.Delay(50);

		Assert.Multiple(() =>
		{
			Assert.That(_time.ActiveTimerCount, Is.Zero);
			Assert.That(_pipe.Last!.MaxConcurrentReads, Is.EqualTo(1));
			Assert.That(_pipe.Opened, Has.Count.EqualTo(1));
		});
	}

	[Test]
	public async Task NoPipe_SaysNotOpen_AndRetriesWithAGrowingWait()
	{
		_pipe.Offline = true;
		await _battery.StartAsync(_api);

		await Eventually(() => _time.ActiveDueTimes.SequenceEqual([_time.Now + TimeSpan.FromSeconds(5)]));
		Assert.That(_battery.Current.IsOpen, Is.False);

		foreach (var next in new[] { 10, 20, 40, 60, 60 })
		{
			_time.Advance(_time.ActiveDueTimes.Single() - _time.Now);
			await Eventually(() => _time.ActiveDueTimes.SequenceEqual([_time.Now + TimeSpan.FromSeconds(next)]));
		}

		Assert.That(_pipe.Names, Has.Count.EqualTo(6));
	}

	[Test]
	public async Task Reconnecting_ResetsTheWaitToFiveSeconds()
	{
		_pipe.Offline = true;
		await _battery.StartAsync(_api);
		await Eventually(() => _time.ActiveDueTimes.SequenceEqual([_time.Now + TimeSpan.FromSeconds(5)]));
		_time.Advance(TimeSpan.FromSeconds(5));
		await Eventually(() => _time.ActiveDueTimes.SequenceEqual([_time.Now + TimeSpan.FromSeconds(10)]));

		_pipe.Offline = false;
		_time.Advance(TimeSpan.FromSeconds(10));
		await Eventually(() => _pipe.Last is not null);
		_pipe.Last!.Push(BatteryJson.Snapshot(Mouse));
		await Eventually(() => _battery.Current.IsOpen);

		_pipe.Last.End();

		await Eventually(() => _time.ActiveDueTimes.SequenceEqual([_time.Now + TimeSpan.FromSeconds(5)]));
		Assert.That(_battery.Current.IsOpen, Is.False);
	}

	[Test]
	public async Task Stop_WhileConnected_LeavesNothingAlive()
	{
		await ConnectAsync(BatteryJson.Snapshot(Mouse));
		var stream = _pipe.Last!;
		await Eventually(() => stream.PendingReads == 1);

		await _battery.StopAsync();
		_time.Advance(TimeSpan.FromMinutes(5));
		await Task.Delay(50);

		Assert.Multiple(() =>
		{
			Assert.That(_battery.IsRunning, Is.False);
			Assert.That(stream.IsDisposed, Is.True);
			Assert.That(stream.PendingReads, Is.Zero);
			Assert.That(_time.ActiveTimerCount, Is.Zero);
			Assert.That(_pipe.Opened, Has.Count.EqualTo(1));
			Assert.That(_battery.Current.IsOpen, Is.False);
		});
	}

	[Test]
	public async Task Stop_WhileWaiting_LeavesNoTimer()
	{
		_pipe.Offline = true;
		await _battery.StartAsync(_api);
		await Eventually(() => _time.ActiveTimerCount == 1);

		await _battery.StopAsync();

		Assert.Multiple(() =>
		{
			Assert.That(_battery.IsRunning, Is.False);
			Assert.That(_time.ActiveTimerCount, Is.Zero);
		});
	}

	[Test]
	public async Task Variables_OnePerVisibleDevice_PlusLowest()
	{
		var hidden = BatteryJson.Device("ghost", "Ghost", 5, hidden: true);
		await ConnectAsync(BatteryJson.Snapshot(Mouse, Keys, hidden));

		var names = _battery.Variables.Select(definition => definition.Name).ToList();
		var mouse = await Read("lunatic_battery_razer_1_percent");
		var lowest = await Read(BatteryVariables.LowestName);
		Assert.Multiple(() =>
		{
			Assert.That(names, Is.EquivalentTo(new[]
			{
				"lunatic_battery_razer_1_percent", "lunatic_battery_steel_2_percent", BatteryVariables.LowestName
			}));
			Assert.That(mouse.Value, Is.EqualTo(82));
			Assert.That(lowest.Value, Is.EqualTo(35));
			Assert.That(_api.DeclarationChanges, Is.GreaterThan(0));
		});
	}

	[Test]
	public async Task Lowest_SkipsHiddenAndUnknown_AndIsUnavailableWithoutAny()
	{
		await ConnectAsync(BatteryJson.Snapshot(
			BatteryJson.Device("a", "A", 60),
			BatteryJson.Device("b", "B", null, level: "Unknown", lit: 0),
			BatteryJson.Device("c", "C", 3, hidden: true)));

		Assert.That((await Read(BatteryVariables.LowestName)).Value, Is.EqualTo(60));

		_pipe.Last!.Push(BatteryJson.Snapshot(BatteryJson.Device("b", "B", null, level: "Unknown", lit: 0)));
		await Eventually(() => _battery.Current.Devices.Count == 1);

		Assert.That(await Read(BatteryVariables.LowestName), Is.EqualTo(VariableReading.Unavailable));
	}

	// A mouse that turns off leaves the snapshot: its variable stays declared with the last value it had.
	[Test]
	public async Task ADeviceThatDisappears_KeepsItsVariableWithTheLastValue()
	{
		await ConnectAsync(BatteryJson.Snapshot(Mouse, Keys));
		await _api.CreateAsync("lunatic_battery_steel_2_percent", VariableType.Numeric, 35, 0);

		_pipe.Last!.Push(BatteryJson.Snapshot(Mouse));
		await Eventually(() => _battery.Current.Devices.Count == 1);

		var keys = await Read("lunatic_battery_steel_2_percent");
		var stored = await _api.GetByNameAsync("lunatic_battery_steel_2_percent");
		Assert.Multiple(() =>
		{
			Assert.That(_battery.Variables.Select(definition => definition.Name),
				Does.Contain("lunatic_battery_steel_2_percent"));
			Assert.That(keys.Value, Is.EqualTo(35));
			Assert.That(stored, Is.Not.Null);
		});
	}

	[Test]
	public async Task ADeviceThatComesBack_UpdatesItsVariable()
	{
		await ConnectAsync(BatteryJson.Snapshot(Mouse, Keys));
		_pipe.Last!.Push(BatteryJson.Snapshot(Mouse));
		await Eventually(() => _battery.Current.Devices.Count == 1);
		_api.ClearRequests();

		_pipe.Last.Push(BatteryJson.Snapshot(Mouse, BatteryJson.Device("steel-2", "Keys", 30, "Keyboard", "Medium", 3)));

		await Eventually(() => _battery.Current.Devices.Count == 2);
		Assert.Multiple(async () =>
		{
			Assert.That((await Read("lunatic_battery_steel_2_percent")).Value, Is.EqualTo(30));
			Assert.That(_api.DefinitionRefreshes, Does.Contain("lunatic-battery-steel-2-percent"));
		});
	}

	// Hiding a device is the user's choice: its variable goes, stored value included.
	[Test]
	public async Task ADeviceThatTurnsHidden_LosesItsVariable()
	{
		await ConnectAsync(BatteryJson.Snapshot(Mouse, Keys));
		await _api.CreateAsync("lunatic_battery_steel_2_percent", VariableType.Numeric, 35, 0);
		var declared = _api.DeclarationChanges;

		_pipe.Last!.Push(BatteryJson.Snapshot(Mouse,
			BatteryJson.Device("steel-2", "Keys", 35, "Keyboard", "Medium", 3, hidden: true)));

		await Eventually(() => _battery.Variables.Count == 2);
		await Eventually(() => _api.DeclarationChanges > declared);
		await Eventually(() => _api.GetByNameAsync("lunatic_battery_steel_2_percent").Result is null);
		Assert.That(await Read("lunatic_battery_steel_2_percent"), Is.EqualTo(VariableReading.Unavailable));
	}

	[Test]
	public async Task Lowest_IgnoresDevicesThatDisappeared()
	{
		await ConnectAsync(BatteryJson.Snapshot(Mouse, Keys));
		Assert.That((await Read(BatteryVariables.LowestName)).Value, Is.EqualTo(35));

		_pipe.Last!.Push(BatteryJson.Snapshot(Mouse));
		await Eventually(() => _battery.Current.Devices.Count == 1);

		Assert.That((await Read(BatteryVariables.LowestName)).Value, Is.EqualTo(82));
	}

	[Test]
	public async Task ANewValue_AsksTheHostToRefreshThatVariable()
	{
		await ConnectAsync(BatteryJson.Snapshot(Mouse, Keys));
		_api.ClearRequests();

		_pipe.Last!.Push(BatteryJson.Snapshot(BatteryJson.Device("razer-1", "Mouse", 81), Keys));

		await Eventually(() => _api.DefinitionRefreshes.Contains("lunatic-battery-razer-1-percent"));
		Assert.That(_api.DefinitionRefreshes, Does.Not.Contain("lunatic-battery-steel-2-percent"));
	}

	[Test]
	public async Task WhileNotOpen_VariablesStayDeclared_WithTheirLastValue()
	{
		await ConnectAsync(BatteryJson.Snapshot(Mouse));

		_pipe.Last!.End();
		await Eventually(() => !_battery.Current.IsOpen);

		var mouse = await Read("lunatic_battery_razer_1_percent");
		var lowest = await Read(BatteryVariables.LowestName);
		Assert.Multiple(() =>
		{
			Assert.That(_battery.Variables, Has.Count.EqualTo(2));
			Assert.That(mouse.Value, Is.EqualTo(82));
			Assert.That(lowest.Value, Is.EqualTo(82));
		});
	}

	[Test]
	public async Task Catalog_RegistersEveryVisibleDevice()
	{
		var catalog = new RecordingBatteryProviderContext();
		await ((IBatteryProvider)_battery).InitializeAsync(catalog);

		await ConnectAsync(BatteryJson.Snapshot(
			BatteryJson.Device("razer-1", "Mouse", 82, "Mouse", charge: "Discharging"),
			BatteryJson.Device("hs-1", "Cascos", 40, "Headset", "Charging", 4, "Charging"),
			BatteryJson.Device("pad-1", "Pad", null, "Gamepad", "Unknown", 0, "Unknown"),
			BatteryJson.Device("ghost", "Ghost", 5, hidden: true)));

		var mouseId = BatteryCatalog.DeviceId("razer-1");
		await Eventually(() => catalog.Latest(mouseId) is not null);
		var mouse = catalog.Latest(mouseId)!;
		var headset = catalog.Latest(BatteryCatalog.DeviceId("hs-1"))!;
		var pad = catalog.Latest(BatteryCatalog.DeviceId("pad-1"))!;
		Assert.Multiple(() =>
		{
			Assert.That(mouse.Name, Is.EqualTo("Mouse"));
			Assert.That(mouse.Kind, Is.EqualTo(BatteryDeviceKinds.Mouse));
			Assert.That(mouse.LevelPercent, Is.EqualTo(82));
			Assert.That(mouse.ChargeState, Is.EqualTo(BatteryChargeState.Discharging));
			Assert.That(mouse.IsConnected, Is.True);
			Assert.That(headset.Kind, Is.EqualTo(BatteryDeviceKinds.Headphones));
			Assert.That(headset.ChargeState, Is.EqualTo(BatteryChargeState.Charging));
			Assert.That(pad.Kind, Is.EqualTo(BatteryDeviceKinds.Controller));
			Assert.That(pad.LevelPercent, Is.Null);
			Assert.That(catalog.Latest(BatteryCatalog.DeviceId("ghost")), Is.Null);
			Assert.That(mouseId, Does.Not.Contain("razer"), "no hardware id in the catalog id");
		});
	}

	[Test]
	public async Task Catalog_KeepsAMissingDeviceAsOutOfReach_AndRemovesAHiddenOne()
	{
		var catalog = new RecordingBatteryProviderContext();
		await ((IBatteryProvider)_battery).InitializeAsync(catalog);
		await ConnectAsync(BatteryJson.Snapshot(Mouse, Keys));
		await Eventually(() => catalog.Latest(BatteryCatalog.DeviceId("steel-2")) is not null);

		_pipe.Last!.Push(BatteryJson.Snapshot(BatteryJson.Device("razer-1", "Mouse", 82, hidden: true)));

		await Eventually(() => catalog.Removed.Contains(BatteryCatalog.DeviceId("razer-1")));
		await Eventually(() => catalog.Latest(BatteryCatalog.DeviceId("steel-2"))!.IsConnected == false);
		Assert.That(catalog.Removed, Does.Not.Contain(BatteryCatalog.DeviceId("steel-2")));
	}

	[Test]
	public async Task Catalog_MarksEveryDeviceOutOfReach_WhenThePipeCloses()
	{
		var catalog = new RecordingBatteryProviderContext();
		await ((IBatteryProvider)_battery).InitializeAsync(catalog);
		await ConnectAsync(BatteryJson.Snapshot(Mouse, Keys));
		await Eventually(() => catalog.Latest(BatteryCatalog.DeviceId("steel-2")) is not null);

		_pipe.Last!.End();

		await Eventually(() => catalog.Latest(BatteryCatalog.DeviceId("razer-1"))!.IsConnected == false
			&& catalog.Latest(BatteryCatalog.DeviceId("steel-2"))!.IsConnected == false);
		Assert.That(catalog.Removed, Is.Empty);
	}

	[Test]
	public async Task Catalog_ThatArrivesLate_GetsTheCurrentDevices()
	{
		await ConnectAsync(BatteryJson.Snapshot(Mouse));
		var catalog = new RecordingBatteryProviderContext();

		await ((IBatteryProvider)_battery).InitializeAsync(catalog);

		Assert.That(catalog.Latest(BatteryCatalog.DeviceId("razer-1")), Is.Not.Null);
	}

	[Test]
	public async Task RealPipeOpener_ConnectsToANamedPipe_AndReadsWhatTheServerSends()
	{
		await using var server = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, 1,
			PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
		var accepted = server.WaitForConnectionAsync();

		await using var client = await BatteryPipe.OpenAsync(_pipeName, CancellationToken.None);
		await accepted;

		// The read starts first: with a zero-size pipe buffer a Windows write waits until the other end reads.
		using var reader = new StreamReader(client, Encoding.UTF8, leaveOpen: true);
		var line = reader.ReadLineAsync();
		await server.WriteAsync(Encoding.UTF8.GetBytes(BatteryJson.Snapshot(Mouse) + "\n"));
		await server.FlushAsync();

		Assert.That(await line.WaitAsync(TimeSpan.FromSeconds(5)), Is.EqualTo(BatteryJson.Snapshot(Mouse)));
	}

	[Test]
	public void RealPipeOpener_GivesUp_WhenNoPipeExists()
	{
		Assert.That(async () => await BatteryPipe.OpenAsync(_pipeName, CancellationToken.None),
			Throws.InstanceOf<TimeoutException>());
	}

	// Lunatic Battery serves a pipe with zero-size buffers and never reads from the client: anything the client
	// writes first waits forever, and the snapshot never arrives.
	[Test]
	public async Task AServerThatNeverReads_StillDeliversTheSnapshot()
	{
		using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
		await using var server = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, 1,
			PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0);
		var serving = Task.Run(async () =>
		{
			await server.WaitForConnectionAsync(stop.Token);
			await server.WriteAsync(Encoding.UTF8.GetBytes(BatteryJson.Snapshot(Mouse, Keys) + "\n"), stop.Token);
			await server.FlushAsync(stop.Token);
		}, stop.Token);
		using var battery = new LunaticBatteryIntegration(_pipeName, BatteryPipe.OpenAsync, TimeProvider.System);

		await battery.StartAsync(_api);

		await Eventually(() => battery.Current.IsOpen);
		Assert.Multiple(() =>
		{
			Assert.That(battery.Current.Devices.Select(device => device.Id), Is.EqualTo(new[] { "razer-1", "steel-2" }));
			Assert.That(battery.Variables.Select(definition => definition.Name),
				Does.Contain(BatteryVariables.PercentName("razer_1")));
			Assert.That(_api.DeclarationChanges, Is.GreaterThan(0));
		});
		await battery.StopAsync();
		await serving.WaitAsync(TimeSpan.FromSeconds(5));
	}

	[Test]
	public void DefaultPipeName_IsLunaticBattery()
	{
		Assert.That(BatteryPipe.DefaultName, Is.EqualTo("lunatic-battery"));
	}

	private async Task ConnectAsync(string snapshot)
	{
		await _battery.StartAsync(_api);
		await Eventually(() => _pipe.Last is not null);
		_pipe.Last!.Push(snapshot);
		await Eventually(() => _battery.Current.IsOpen);
	}

	private ValueTask<VariableReading> Read(string name)
	{
		return _battery.ReadAsync(name.Replace('_', '-'));
	}

	private static async Task Eventually(Func<bool> condition)
	{
		var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
		while (!condition())
		{
			if (DateTime.UtcNow > deadline)
			{
				Assert.Fail("The condition never held.");
			}

			await Task.Delay(10);
		}
	}
}
