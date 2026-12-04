using System.Text.Json.Serialization;
using MacroDeckHost.Application.Deck;
using MacroDeckHost.Application.Devices;
using MacroDeckHost.Application.Ui.Transport;
using MacroDeckHost.Application.Ui.Transport.Messages.Devices;
using MacroDeckHost.Application.Ui.Transport.Messages.Profiles;
using MacroDeckHost.Auth;
using Microsoft.AspNetCore.Mvc;
using ILogger = Serilog.ILogger;

namespace MacroDeckHost.Api.Controllers;

public record TrayPhone(string Name);

public record TrayProfile(string Id, string Name);

public record TrayStateResponse(
	bool Paused,
	[property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] TrayPhone? Phone,
	IReadOnlyList<TrayProfile> Profiles,
	[property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? ActiveProfileId);

public record DeckPauseBody(bool Paused);

public record DeckPauseResponse(bool Paused);

public record ActiveProfileBody(string ProfileId);

// What the Windows tray menu reads and changes. Loopback only, like the other shell endpoints.
[ApiController]
[Route("api/host")]
public class HostTrayController : ControllerBase
{
	private readonly IDeckPauseState _pause;
	private readonly IUiTransportMessageHandler<GetDevicesRequest, GetDevicesResponse> _getDevices;
	private readonly IUiTransportMessageHandler<GetProfilesRequest, GetProfilesResponse> _getProfiles;

	private readonly IUiTransportMessageHandler<OpenProfileOnDeviceRequest, OpenProfileOnDeviceResponse>
		_openProfileOnDevice;

	private readonly DeckClientTracker _deckClients;
	private readonly DeviceConnectionTracker _connections;
	private readonly ILogger _logger;

	public HostTrayController(
		IDeckPauseState pause,
		IUiTransportMessageHandler<GetDevicesRequest, GetDevicesResponse> getDevices,
		IUiTransportMessageHandler<GetProfilesRequest, GetProfilesResponse> getProfiles,
		IUiTransportMessageHandler<OpenProfileOnDeviceRequest, OpenProfileOnDeviceResponse> openProfileOnDevice,
		DeckClientTracker deckClients,
		DeviceConnectionTracker connections,
		ILogger logger)
	{
		_pause = pause;
		_getDevices = getDevices;
		_getProfiles = getProfiles;
		_openProfileOnDevice = openProfileOnDevice;
		_deckClients = deckClients;
		_connections = connections;
		_logger = logger.ForContext<HostTrayController>();
	}

	[HttpGet("tray-state")]
	public async Task<IActionResult> TrayState(CancellationToken ct)
	{
		if (!LoopbackConnection.IsTrusted(HttpContext))
		{
			return NotFound();
		}

		var devices = (await _getDevices.Handle(new GetDevicesRequest(), ct)).Devices;
		var profiles = (await _getProfiles.Handle(new GetProfilesRequest(), ct)).Profiles
			.Select(profile => new TrayProfile(profile.Id, profile.Name))
			.ToList();

		var phone = MostRecentPhone(devices);
		var activeProfileId = phone is null ? null : ActiveProfileOf(phone, profiles);

		return Ok(new TrayStateResponse(_pause.IsPaused,
			phone is null ? null : new TrayPhone(phone.Name),
			profiles,
			activeProfileId));
	}

	[HttpPost("deck-pause")]
	public IActionResult DeckPause(DeckPauseBody body)
	{
		if (!LoopbackConnection.IsTrusted(HttpContext))
		{
			return NotFound();
		}

		_pause.SetPaused(body.Paused);
		return Ok(new DeckPauseResponse(_pause.IsPaused));
	}

	[HttpPost("active-profile")]
	public async Task<IActionResult> ActiveProfile(ActiveProfileBody body, CancellationToken ct)
	{
		if (!LoopbackConnection.IsTrusted(HttpContext))
		{
			return NotFound();
		}

		var profiles = (await _getProfiles.Handle(new GetProfilesRequest(), ct)).Profiles;
		if (!profiles.Any(profile => string.Equals(profile.Id, body.ProfileId, StringComparison.Ordinal)))
		{
			return NotFound();
		}

		var devices = (await _getDevices.Handle(new GetDevicesRequest(), ct)).Devices;
		// Only deck clients switch: the editor and the integration providers have no deck to show.
		foreach (var device in devices.Where(device => device.Online && IsDeckDevice(device)))
		{
			if (!Guid.TryParse(device.Id, out var id))
			{
				continue;
			}

			// A device that drops or rejects the change does not fail the tray: the others still switch.
			try
			{
				await _openProfileOnDevice.Handle(
					new OpenProfileOnDeviceRequest { Id = id, ProfileId = body.ProfileId },
					ct);
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception ex)
			{
				_logger.Warning(ex, "The tray could not switch device {DeviceId} to profile {ProfileId}.", id,
					body.ProfileId);
			}
		}

		return Ok();
	}

	private Device? MostRecentPhone(IEnumerable<Device> devices)
	{
		var connectedAt = _connections.LatestDeviceConnections();

		return devices
			.Where(device => device.Online && IsDeckDevice(device))
			.OrderByDescending(device => Guid.TryParse(device.Id, out var id)
				&& connectedAt.TryGetValue(id, out var at)
					? at
					: DateTime.MinValue)
			.FirstOrDefault();
	}

	private string? ActiveProfileOf(Device phone, IReadOnlyList<TrayProfile> profiles)
	{
		var current = _deckClients.Snapshot()
			.FirstOrDefault(client => string.Equals(client.DeviceId, phone.Id, StringComparison.OrdinalIgnoreCase))
			?.ProfileId;

		if (Exists(current, profiles))
		{
			return current;
		}

		return Exists(phone.StartupProfileId, profiles) ? phone.StartupProfileId : null;
	}

	private static bool Exists(string? profileId, IReadOnlyList<TrayProfile> profiles)
	{
		return !string.IsNullOrEmpty(profileId)
			&& profiles.Any(profile => string.Equals(profile.Id, profileId, StringComparison.Ordinal));
	}

	// The editor and integration providers also register as devices; only deck clients count as the phone.
	private static bool IsDeckDevice(Device device)
	{
		return device.ClientType is not ("admin-ui" or "provider");
	}
}
