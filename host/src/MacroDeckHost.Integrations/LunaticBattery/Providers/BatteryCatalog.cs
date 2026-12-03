using System.Security.Cryptography;
using System.Text;
using MacroDeck.Sdk.Batteries;
using MacroDeckHost.Integrations.LunaticBattery.Models;

namespace MacroDeckHost.Integrations.LunaticBattery.Providers;

// Mirrors the visible devices into the host battery catalog (ADR 0109). Only what changed is published. A
// device that turns hidden is removed. A device that leaves the list, or every device while Lunatic Battery is
// not open, stays in the catalog as out of reach (IsConnected false) with its last reading.
internal sealed class BatteryCatalog : IDisposable
{
	private readonly SemaphoreSlim _gate = new(1, 1);
	private readonly Dictionary<string, BatteryDevice> _published = new(StringComparer.Ordinal);

	private IBatteryProviderContext? _context;

	// The catalog id: "lb-" and 16 hex characters of a hash, so no hardware id leaves the integration.
	public static string DeviceId(string pipeId)
	{
		ArgumentNullException.ThrowIfNull(pipeId);

		var hash = SHA256.HashData(Encoding.UTF8.GetBytes("lunatic-battery:" + pipeId));
		return "lb-" + Convert.ToHexStringLower(hash)[..16];
	}

	public async Task AttachAsync(IBatteryProviderContext context, BatterySnapshot current, CancellationToken token)
	{
		await _gate.WaitAsync(token).ConfigureAwait(false);
		try
		{
			_context = context;
			_published.Clear();
			await ApplyCoreAsync(current, token).ConfigureAwait(false);
		}
		finally
		{
			_gate.Release();
		}
	}

	public async Task DetachAsync(CancellationToken token)
	{
		await _gate.WaitAsync(token).ConfigureAwait(false);
		try
		{
			_context = null;
			_published.Clear();
		}
		finally
		{
			_gate.Release();
		}
	}

	public async Task ApplyAsync(BatterySnapshot snapshot, CancellationToken token)
	{
		await _gate.WaitAsync(token).ConfigureAwait(false);
		try
		{
			await ApplyCoreAsync(snapshot, token).ConfigureAwait(false);
		}
		finally
		{
			_gate.Release();
		}
	}

	public void Dispose()
	{
		_gate.Dispose();
	}

	internal static BatteryDevice ToCatalog(LunaticBatteryDevice device)
	{
		var name = device.DisplayName.Trim();
		return new BatteryDevice
		{
			Id = DeviceId(device.Id),
			Name = name.Length > 128 ? name[..128] : name,
			Kind = device.Kind switch
			{
				DeviceKind.Mouse => BatteryDeviceKinds.Mouse,
				DeviceKind.Keyboard => BatteryDeviceKinds.Keyboard,
				DeviceKind.Headset => BatteryDeviceKinds.Headphones,
				DeviceKind.Gamepad => BatteryDeviceKinds.Controller,
				_ => BatteryDeviceKinds.Other
			},
			LevelPercent = device.Percent,
			ChargeState = device.Charge switch
			{
				DeviceCharge.Discharging => BatteryChargeState.Discharging,
				DeviceCharge.Charging => BatteryChargeState.Charging,
				DeviceCharge.Full => BatteryChargeState.Full,
				_ => BatteryChargeState.Unknown
			},
			IsConnected = true
		};
	}

	private async Task ApplyCoreAsync(BatterySnapshot snapshot, CancellationToken token)
	{
		if (_context is not { } context)
		{
			return;
		}

		var visible = snapshot.Devices.Where(device => !device.Hidden).Select(ToCatalog)
			.ToDictionary(device => device.Id, StringComparer.Ordinal);
		var hidden = snapshot.Devices.Where(device => device.Hidden).Select(device => DeviceId(device.Id)).ToHashSet();

		foreach (var id in _published.Keys.Where(hidden.Contains).ToList())
		{
			await context.RemoveAsync(id, token).ConfigureAwait(false);
			_published.Remove(id);
		}

		var changes = new List<BatteryDevice>();
		foreach (var (id, known) in _published)
		{
			if (!visible.ContainsKey(id) && known.IsConnected)
			{
				changes.Add(known with { IsConnected = false });
			}
		}

		foreach (var device in visible.Values)
		{
			if (_published.TryGetValue(device.Id, out var known))
			{
				if (known != device)
				{
					changes.Add(device);
				}
			}
			else if (await MakeRoomAsync(context, visible, changes, token).ConfigureAwait(false))
			{
				changes.Add(device);
				_published[device.Id] = device;
			}
		}

		foreach (var change in changes)
		{
			_published[change.Id] = change;
		}

		if (changes.Count > 0)
		{
			await context.PublishAsync(changes, token).ConfigureAwait(false);
		}
	}

	// The catalog holds 64 devices per provider: an out-of-reach device makes way for a new one.
	private async Task<bool> MakeRoomAsync(
		IBatteryProviderContext context,
		Dictionary<string, BatteryDevice> visible,
		List<BatteryDevice> changes,
		CancellationToken token)
	{
		if (_published.Count < BatteryLimits.MaxDevicesPerProvider)
		{
			return true;
		}

		var stale = _published.Keys.FirstOrDefault(id => !visible.ContainsKey(id));
		if (stale is null)
		{
			return false;
		}

		await context.RemoveAsync(stale, token).ConfigureAwait(false);
		_published.Remove(stale);
		changes.RemoveAll(change => change.Id == stale);
		return true;
	}
}
