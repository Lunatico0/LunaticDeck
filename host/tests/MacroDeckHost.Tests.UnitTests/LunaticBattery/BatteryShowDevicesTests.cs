using MacroDeckHost.Integrations.LunaticBattery.Actions;
using System.Text.Json;
using MacroDeck.Localization;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.Ui;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeckHost.Integrations.LunaticBattery;
using MacroDeckHost.Integrations.LunaticBattery.Models;
using MacroDeckHost.Integrations.LunaticBattery.Widgets;
using MacroDeckHost.Localization;
using MacroDeckHost.Tests.UnitTests.TestSupport;
using static MacroDeckHost.Tests.UnitTests.LunaticBattery.BatteryWidgetConfigTests;
using DeviceTexts = MacroDeckHost.Localization.AppStrings.Integrations.LunaticBattery.Devices;
using Errors = MacroDeckHost.Localization.AppStrings.Integrations.LunaticBattery.Errors;
using Strings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticBattery.Widget;

namespace MacroDeckHost.Tests.UnitTests.LunaticBattery;

// "View batteries": the action a tap runs when the user gave the widget none. It opens a list of every device
// Lunatic Battery detected on the client that tapped, built when it opens.
[TestFixture]
internal sealed class BatteryShowDevicesTests
{
	[Test]
	public void TheIntegration_DeclaresTheAction()
	{
		using var integration = new LunaticBatteryIntegration();

		var action = integration.Actions.Single(candidate => candidate.Id == ShowDevicesActionDefinition.ActionId);

		Assert.Multiple(() =>
		{
			Assert.That(action.Parameters, Is.Empty);
			Assert.That(TestLocalization.Resolve(action.Name, "en"), Is.EqualTo("View batteries"));
			Assert.That(TestLocalization.Resolve(action.Name, "es"), Is.EqualTo("Ver baterías"));
		});
	}

	[Test]
	public void TheIntegration_OffersTheDialogSurface()
	{
		using var integration = new LunaticBatteryIntegration();

		Assert.That(integration.Surfaces.Select(surface => surface.Kind), Does.Contain(UiSurfaceKinds.Dialog));
	}

	[Test]
	public async Task Running_OpensTheModalOnTheClientThatTapped_AndDoesNotWait()
	{
		var ui = new FakeUi();
		var executor = new ShowDevicesActionDefinition().CreateExecutor();

		var result = await executor.ExecuteAsync(Context(ui, "phone-7"));

		Assert.Multiple(() =>
		{
			Assert.That(result.Status, Is.EqualTo(ActionResultStatus.Succeeded));
			Assert.That(ui.Opened, Has.Count.EqualTo(1));
			Assert.That(ui.Opened[0].Origin, Is.EqualTo("phone-7"));
			Assert.That(ui.Opened[0].Modal.ViewId, Is.EqualTo(BatteryUiProvider.DevicesViewId));
			Assert.That(TestLocalization.Resolve(ui.Opened[0].Modal.Title, "en"), Is.Not.Empty);
		});
	}

	[Test]
	public async Task Running_WithNoScreen_IsStillASuccess()
	{
		var result = await new ShowDevicesActionDefinition().CreateExecutor().ExecuteAsync(Context(null, null));

		Assert.That(result.Status, Is.EqualTo(ActionResultStatus.Succeeded));
	}

	[Test]
	public async Task TheDialog_ListsEveryDetectedDevice_WithItsStateAndLastReading()
	{
		var read = new DateTimeOffset(2026, 11, 28, 15, 40, 12, TimeSpan.Zero);
		var source = new FakeSource(new BatterySnapshot(true,
		[
			Device("m", 82, "Mouse", lastReadAt: read),
			Device("k", 14, "Keyboard", level: DeviceLevel.Low),
			Device("g", 64, "Gamepad", level: DeviceLevel.Charging, charge: DeviceCharge.Charging),
			new LunaticBatteryDevice("h", "Headset", DeviceKind.Headset, null, DeviceCharge.Unknown, DeviceLevel.Unknown, 0, 20, false, false)
		]));

		await using var session = await Open(source);

		var text = Everything(session);
		Assert.Multiple(() =>
		{
			Assert.That(text, Does.Contain("Mouse").And.Contain("Keyboard").And.Contain("Gamepad").And.Contain("Headset"));
			Assert.That(text, Does.Contain("82").And.Contain("14").And.Contain("64"));
			Assert.That(text, Does.Contain("Integrations.LunaticBattery.Devices.Charging"), "charging is said in words, not only a color");
			Assert.That(text, Does.Contain("Integrations.LunaticBattery.Devices.Low"), "low is said in words, not only a color");
			Assert.That(text, Does.Contain("Integrations.LunaticBattery.Devices.NoReading"));
			Assert.That(text, Does.Contain("Integrations.LunaticBattery.Devices.LastRead"));
		});
	}

	[Test]
	public async Task TheDialog_IgnoresTheWidgetsChoice_AndShowsEveryDevice()
	{
		var source = new FakeSource(new BatterySnapshot(true, [Device("m", 82, "Mouse"), Device("k", 40, "Keyboard")]));

		await using var session = await Open(source);

		Assert.That(Everything(session), Does.Contain("Mouse").And.Contain("Keyboard"));
	}

	[Test]
	public async Task TheDialog_LeavesOutTheDevicesTheUserHidInLunaticBattery()
	{
		var source = new FakeSource(new BatterySnapshot(true, [Device("m", 82, "Mouse"), Device("x", 40, "Secret", hidden: true)]));

		await using var session = await Open(source);

		Assert.That(Everything(session), Does.Contain("Mouse").And.Not.Contain("Secret"));
	}

	[Test]
	public async Task TheDialog_WhenLunaticBatteryIsNotOpen_SaysWhatHappenedAndHowToContinue()
	{
		await using var session = await Open(new FakeSource(BatterySnapshot.NotOpen));

		var text = Everything(session);
		Assert.Multiple(() =>
		{
			Assert.That(text, Does.Contain("Integrations.LunaticBattery.Errors.NotOpen"));
			Assert.That(text, Does.Contain("Integrations.LunaticBattery.Errors.NotOpenHow"));
		});
	}

	[Test]
	public async Task TheDialog_WhenThereAreNoDevices_SaysSo()
	{
		await using var session = await Open(new FakeSource(new BatterySnapshot(true, [])));

		Assert.That(Everything(session), Does.Contain("Integrations.LunaticBattery.Devices.None"));
	}

	[Test]
	public async Task TheDialog_IsBuiltWhenItOpens_WithNoSubscriptionAndNoTimer()
	{
		var source = new FakeSource(new BatterySnapshot(true, [Device("m", 82, "Mouse")]));

		await using var session = await Open(source);
		var before = Everything(session);
		source.Publish(new BatterySnapshot(true, [Device("m", 5, "Mouse")]));

		Assert.Multiple(() =>
		{
			Assert.That(source.Subscribers, Is.Zero);
			Assert.That(Everything(session), Is.EqualTo(before), "what was read when it opened stays on screen");
		});
	}

	[Test]
	public async Task TheProvider_OnlyServesItsOwnDialog()
	{
		var provider = new BatteryUiProvider(new FakeSource(BatterySnapshot.NotOpen));

		var other = await provider.CreateSessionAsync(DialogRequest("some-other-dialog"), CancellationToken.None);

		Assert.That(other, Is.Null);
	}

	[TestCase("en")]
	[TestCase("es")]
	public void EveryNewText_HasAnAuthoredString_InThatLanguage(string culture)
	{
		LocalizedText[] texts =
		[
			DeviceTexts.ActionName(), DeviceTexts.ActionDescription(), DeviceTexts.Title(), DeviceTexts.Charging(), DeviceTexts.Low(),
			DeviceTexts.NoReading(), DeviceTexts.LastRead("14:03"), DeviceTexts.None(), Errors.NotOpenHow(),
			Strings.Config.Devices(), Strings.Config.DevicesDescription(), Strings.Config.MaxDevices(),
			Strings.Config.MaxDevicesDescription(), Strings.Config.AllDevices(), Strings.Config.DeviceAbsent("kbd-1")
		];

		Assert.Multiple(() =>
		{
			foreach (var text in texts)
			{
				var resolved = TestLocalization.Resolve(text, culture);
				Assert.That(resolved, Is.Not.Null.And.Not.Empty);
				Assert.That(resolved, Does.Not.StartWith("Integrations."), "no authored string, the key came back");
				Assert.That(resolved, Does.Not.Contain("!"));
				Assert.That(resolved, Does.Not.Contain("—").And.Not.Contain("–"));
			}
		});
	}

	[Test]
	public void TheSpanishTexts_AreNotTheEnglishOnes()
	{
		Assert.Multiple(() =>
		{
			Assert.That(TestLocalization.Resolve(DeviceTexts.Title(), "es"), Is.Not.EqualTo(TestLocalization.Resolve(DeviceTexts.Title(), "en")));
			Assert.That(TestLocalization.Resolve(Errors.NotOpenHow(), "es"), Is.Not.EqualTo(TestLocalization.Resolve(Errors.NotOpenHow(), "en")));
			Assert.That(TestLocalization.Resolve(Strings.Config.MaxDevices(), "es"),
				Is.Not.EqualTo(TestLocalization.Resolve(Strings.Config.MaxDevices(), "en")));
		});
	}

	private static async Task<MacroDeck.Sdk.Ui.IUiSession> Open(IBatteryWidgetSource source)
	{
		var session = await new BatteryUiProvider(source).CreateSessionAsync(DialogRequest(BatteryUiProvider.DevicesViewId), CancellationToken.None);
		Assert.That(session, Is.Not.Null);
		return session!;
	}

	private static string Everything(MacroDeck.Sdk.Ui.IUiSession session)
	{
		return string.Join("\n", Walk(session.BuildTree().Root)
			.SelectMany(node => node.Properties.Values.Select(value => value.GetRawText())));
	}

	private static UiSessionRequest DialogRequest(string viewId)
	{
		return new UiSessionRequest
		{
			UiModelVersion = 1,
			Surface = new UiSurface
			{
				Kind = UiSurfaceKinds.Dialog,
				SessionMode = UiSessionModes.Exclusive,
				Attributes = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
				{
					[UiDialogSurfaceAttributes.ViewId] = JsonSerializer.SerializeToElement(viewId)
				}
			}
		};
	}

	private static ActionExecutionContext Context(IUiInteractions? ui, string? origin)
	{
		return new ActionExecutionContext
		{
			Parameters = new Dictionary<string, object>(),
			Ui = ui,
			OriginClientId = origin,
			CancellationToken = CancellationToken.None
		};
	}

	private sealed class FakeUi : IUiInteractions
	{
		public List<(string? Origin, ModalDefinition Modal)> Opened { get; } = [];

		public Task<bool> ShowModalAsync(string? originClientId, ModalDefinition modal, CancellationToken cancellationToken = default)
		{
			Opened.Add((originClientId, modal));
			return Task.FromResult(true);
		}

		public Task<ModalResult<T>> ShowModalAsync<T>(string? originClientId, ModalDefinition modal, CancellationToken cancellationToken = default)
		{
			throw new InvalidOperationException("The list shows something, it asks nothing: it must not wait for an answer.");
		}
	}
}
