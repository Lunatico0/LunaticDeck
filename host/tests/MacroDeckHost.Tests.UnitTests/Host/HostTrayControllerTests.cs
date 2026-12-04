using System.Net;
using MacroDeckHost.Api.Controllers;
using MacroDeckHost.Application.Configuration;
using MacroDeckHost.Application.Deck;
using MacroDeckHost.Application.Devices;
using MacroDeckHost.Application.Ui.Transport;
using MacroDeckHost.Application.Ui.Transport.Messages.Devices;
using MacroDeckHost.Application.Ui.Transport.Messages.Profiles;
using MacroDeckHost.Tests.UnitTests.Auth;
using MacroDeckHost.Tests.UnitTests.Triggers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace MacroDeckHost.Tests.UnitTests.Host;

[TestFixture]
public class HostTrayControllerTests
{
	private sealed class FakeGetDevices : IUiTransportMessageHandler<GetDevicesRequest, GetDevicesResponse>
	{
		public List<Device> Devices { get; } = [];

		public ValueTask<GetDevicesResponse> Handle(GetDevicesRequest request, CancellationToken cancellationToken)
		{
			return ValueTask.FromResult(new GetDevicesResponse { Devices = Devices });
		}
	}

	private sealed class FakeGetProfiles : IUiTransportMessageHandler<GetProfilesRequest, GetProfilesResponse>
	{
		public List<Profile> Profiles { get; } = [];

		public ValueTask<GetProfilesResponse> Handle(GetProfilesRequest request, CancellationToken cancellationToken)
		{
			return ValueTask.FromResult(new GetProfilesResponse { Profiles = Profiles });
		}
	}

	private sealed class FakeOpenProfile
		: IUiTransportMessageHandler<OpenProfileOnDeviceRequest, OpenProfileOnDeviceResponse>
	{
		public List<(Guid Id, string ProfileId)> Calls { get; } = [];

		public HashSet<Guid> Throwing { get; } = [];

		public ValueTask<OpenProfileOnDeviceResponse> Handle(
			OpenProfileOnDeviceRequest request,
			CancellationToken cancellationToken)
		{
			Calls.Add((request.Id, request.ProfileId));

			if (Throwing.Contains(request.Id))
			{
				throw new InvalidOperationException("The device dropped the change.");
			}

			return ValueTask.FromResult(new OpenProfileOnDeviceResponse { Success = true });
		}
	}

	private DeckPauseState _pause = null!;
	private FakeGetDevices _devices = null!;
	private FakeGetProfiles _profiles = null!;
	private FakeOpenProfile _openProfile = null!;
	private DeckClientTracker _deckClients = null!;
	private ManualTimeProvider _time = null!;
	private DeviceConnectionTracker _connections = null!;

	[SetUp]
	public void SetUp()
	{
		_pause = new DeckPauseState();
		_devices = new FakeGetDevices();
		_profiles = new FakeGetProfiles();
		_openProfile = new FakeOpenProfile();
		_deckClients = new DeckClientTracker(Serilog.Core.Logger.None);
		_time = new ManualTimeProvider();
		_connections = new DeviceConnectionTracker(new RecordingEventBus(), _time, _deckClients);
		_profiles.Profiles.Add(new Profile { Id = "p-main", Name = "Main" });
		_profiles.Profiles.Add(new Profile { Id = "p-stream", Name = "Stream" });
		_profiles.Profiles.Add(new Profile { Id = "p-games", Name = "Games" });
	}

	private HostTrayController CreateController(bool trusted = true)
	{
		var httpContext = new DefaultHttpContext
		{
			Connection =
			{
				LocalPort = TestListenerPorts.Loopback,
				RemoteIpAddress = trusted ? IPAddress.Loopback : IPAddress.Parse("192.168.1.10")
			},
			Request =
			{
				Host = new HostString("127.0.0.1", TestListenerPorts.Loopback),
				Headers =
				{
					[LoopbackSecret.HeaderName] = TestListenerPorts.LoopbackSecret
				}
			}
		};

		return new HostTrayController(_pause, _devices, _profiles, _openProfile, _deckClients, _connections,
			Serilog.Core.Logger.None)
		{
			ControllerContext = new ControllerContext { HttpContext = httpContext }
		};
	}

	private Guid AddDevice(string name, bool online, string clientType = "web-client", string? startup = null)
	{
		var id = Guid.NewGuid();
		_devices.Devices.Add(new Device
		{
			Id = id.ToString("D"),
			Name = name,
			Online = online,
			ClientType = clientType,
			StartupProfileId = startup
		});
		return id;
	}

	private void Connect(Guid deviceId, string connectionId)
	{
		_connections.Attach(connectionId, deviceId, () => { });
		_connections.Register(connectionId, "client-" + connectionId);
		_time.Advance(TimeSpan.FromSeconds(1));
	}

	private static TrayStateResponse StateOf(IActionResult result)
	{
		return (TrayStateResponse)((OkObjectResult)result).Value!;
	}

	[Test]
	public async Task Tray_state_without_a_phone_lists_profiles_in_order_and_no_active_profile()
	{
		AddDevice("Old tablet", online: false, startup: "p-main");

		var state = StateOf(await CreateController().TrayState(CancellationToken.None));

		Assert.Multiple(() =>
		{
			Assert.That(state.Paused, Is.False);
			Assert.That(state.Phone, Is.Null);
			Assert.That(state.ActiveProfileId, Is.Null);
			Assert.That(state.Profiles.Select(p => p.Id), Is.EqualTo(new[] { "p-main", "p-stream", "p-games" }));
			Assert.That(state.Profiles.Select(p => p.Name), Is.EqualTo(new[] { "Main", "Stream", "Games" }));
		});
	}

	[Test]
	public async Task Tray_state_picks_the_most_recently_connected_phone_and_its_current_profile()
	{
		var older = AddDevice("Old phone", online: true, startup: "p-main");
		var newer = AddDevice("Pixel", online: true, startup: "p-main");
		var editor = AddDevice("Editor", online: true, clientType: "admin-ui");
		Connect(older, "c1");
		Connect(newer, "c2");
		Connect(editor, "c3");
		_deckClients.Report("client-c1", older, "p-games", "root");
		_deckClients.Report("client-c2", newer, "p-stream", "root");

		var state = StateOf(await CreateController().TrayState(CancellationToken.None));

		Assert.Multiple(() =>
		{
			Assert.That(state.Phone, Is.Not.Null);
			Assert.That(state.Phone!.Name, Is.EqualTo("Pixel"));
			Assert.That(state.ActiveProfileId, Is.EqualTo("p-stream"));
		});
	}

	[Test]
	public async Task Tray_state_falls_back_to_the_startup_profile_when_the_current_one_is_unknown()
	{
		var phone = AddDevice("Pixel", online: true, startup: "p-games");
		Connect(phone, "c1");

		var state = StateOf(await CreateController().TrayState(CancellationToken.None));

		Assert.Multiple(() =>
		{
			Assert.That(state.Phone!.Name, Is.EqualTo("Pixel"));
			Assert.That(state.ActiveProfileId, Is.EqualTo("p-games"));
		});
	}

	[Test]
	public async Task Tray_state_reports_the_pause()
	{
		_pause.SetPaused(true);

		var state = StateOf(await CreateController().TrayState(CancellationToken.None));

		Assert.That(state.Paused, Is.True);
	}

	[Test]
	public void Deck_pause_changes_and_returns_the_state()
	{
		var controller = CreateController();

		var paused = (DeckPauseResponse)((OkObjectResult)controller.DeckPause(new DeckPauseBody(true))).Value!;
		var pausedState = _pause.IsPaused;
		var resumed = (DeckPauseResponse)((OkObjectResult)controller.DeckPause(new DeckPauseBody(false))).Value!;

		Assert.Multiple(() =>
		{
			Assert.That(paused.Paused, Is.True);
			Assert.That(pausedState, Is.True);
			Assert.That(resumed.Paused, Is.False);
			Assert.That(_pause.IsPaused, Is.False);
		});
	}

	[Test]
	public async Task Active_profile_opens_the_profile_on_every_connected_device()
	{
		var first = AddDevice("Pixel", online: true);
		var second = AddDevice("Tablet", online: true, clientType: "native");
		AddDevice("Offline", online: false);

		var result = await CreateController().ActiveProfile(new ActiveProfileBody("p-stream"), CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(result, Is.TypeOf<OkResult>());
			Assert.That(_openProfile.Calls, Is.EquivalentTo(new[] { (first, "p-stream"), (second, "p-stream") }));
		});
	}

	[Test]
	public async Task Active_profile_skips_the_editor_and_the_providers()
	{
		var phone = AddDevice("Pixel", online: true);
		AddDevice("Editor", online: true, clientType: "admin-ui");
		AddDevice("Spotify provider", online: true, clientType: "provider");

		var result = await CreateController().ActiveProfile(new ActiveProfileBody("p-stream"), CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(result, Is.TypeOf<OkResult>());
			Assert.That(_openProfile.Calls, Is.EqualTo(new[] { (phone, "p-stream") }));
		});
	}

	[Test]
	public async Task Active_profile_keeps_switching_the_other_devices_when_one_throws()
	{
		var broken = AddDevice("Broken tablet", online: true);
		var phone = AddDevice("Pixel", online: true);
		_openProfile.Throwing.Add(broken);

		var result = await CreateController().ActiveProfile(new ActiveProfileBody("p-stream"), CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(result, Is.TypeOf<OkResult>());
			Assert.That(_openProfile.Calls, Is.EqualTo(new[] { (broken, "p-stream"), (phone, "p-stream") }));
		});
	}

	[Test]
	public async Task Active_profile_succeeds_with_no_device_connected()
	{
		var result = await CreateController().ActiveProfile(new ActiveProfileBody("p-main"), CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(result, Is.TypeOf<OkResult>());
			Assert.That(_openProfile.Calls, Is.Empty);
		});
	}

	[Test]
	public async Task Active_profile_returns_not_found_for_an_unknown_profile()
	{
		AddDevice("Pixel", online: true);

		var result = await CreateController().ActiveProfile(new ActiveProfileBody("p-missing"), CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(result, Is.TypeOf<NotFoundResult>());
			Assert.That(_openProfile.Calls, Is.Empty);
		});
	}

	[Test]
	public async Task Every_endpoint_returns_not_found_without_a_trusted_loopback()
	{
		AddDevice("Pixel", online: true);
		var controller = CreateController(trusted: false);

		var tray = await controller.TrayState(CancellationToken.None);
		var pause = controller.DeckPause(new DeckPauseBody(true));
		var active = await controller.ActiveProfile(new ActiveProfileBody("p-main"), CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(tray, Is.TypeOf<NotFoundResult>());
			Assert.That(pause, Is.TypeOf<NotFoundResult>());
			Assert.That(active, Is.TypeOf<NotFoundResult>());
			Assert.That(_pause.IsPaused, Is.False);
			Assert.That(_openProfile.Calls, Is.Empty);
		});
	}
}
