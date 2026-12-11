using MacroDeckHost.Integrations.LunaticSonar.Models;

namespace MacroDeckHost.Integrations.LunaticSonar.Actions;

// What the output actions read from Sonar, shared by every button and channel so many buttons cost one request.
// Nothing here runs on its own: no timer, no polling. A read happens only when a button asks for its state or
// the user taps one, and the host only asks for the state of buttons that carry the action.
internal sealed class SonarOutputReader
{
	// The device each channel plays on, the part that moves: shared for a second.
	public static readonly TimeSpan RedirectionsLife = TimeSpan.FromSeconds(1);

	// The list of devices and their names, which only change when something is plugged or unplugged.
	public static readonly TimeSpan DevicesLife = TimeSpan.FromSeconds(10);

	private readonly TimeProvider _time;
	private readonly Lock _lock = new();
	private readonly Dictionary<string, string> _names = new(StringComparer.Ordinal);

	private Entry<IReadOnlyDictionary<string, string>>? _redirections;
	private Entry<IReadOnlyList<SonarOutputDevice>>? _devices;

	public SonarOutputReader(TimeProvider time)
	{
		_time = time;
	}

	// The device each channel plays on. Fresh is for a tap: a cached answer could be a second old.
	public async Task<IReadOnlyDictionary<string, string>> GetRedirectionsAsync(
		SonarTarget target,
		bool fresh,
		CancellationToken cancellationToken)
	{
		Task<IReadOnlyDictionary<string, string>> read;
		lock (_lock)
		{
			read = Reuse(ref _redirections, target.Web, RedirectionsLife, fresh,
				() => target.Client.GetOutputRedirectionsAsync(target.Web, CancellationToken.None));
		}

		return await read.WaitAsync(cancellationToken).ConfigureAwait(false);
	}

	// The active physical outputs, in the order Sonar lists them.
	public async Task<IReadOnlyList<SonarOutputDevice>> GetDevicesAsync(
		SonarTarget target,
		bool fresh,
		CancellationToken cancellationToken)
	{
		Task<IReadOnlyList<SonarOutputDevice>> read;
		lock (_lock)
		{
			read = Reuse(ref _devices, target.Web, DevicesLife, fresh, async () =>
			{
				var devices = await target.Client.GetOutputDevicesAsync(target.Web, CancellationToken.None)
					.ConfigureAwait(false);
				Remember(devices);
				return devices;
			});
		}

		return await read.WaitAsync(cancellationToken).ConfigureAwait(false);
	}

	// A tap changes what Sonar reports: the next state read must not come from before it.
	public void ForgetRedirections()
	{
		lock (_lock)
		{
			_redirections = null;
		}
	}

	// The last name Sonar gave this device, so a button keeps its label while the device is unplugged.
	public string? NameOf(string deviceId)
	{
		lock (_lock)
		{
			return _names.GetValueOrDefault(deviceId);
		}
	}

	private void Remember(IReadOnlyList<SonarOutputDevice> devices)
	{
		lock (_lock)
		{
			foreach (var device in devices)
			{
				_names[device.Id] = device.Name;
			}
		}
	}

	// A failed read is kept for the same short life, so a Sonar that is down is not asked again by every button.
	private Task<T> Reuse<T>(ref Entry<T>? slot, Uri web, TimeSpan life, bool fresh, Func<Task<T>> read)
	{
		var now = _time.GetUtcNow();
		if (!fresh && slot is { } entry && entry.Web == web && now - entry.At < life)
		{
			return entry.Read;
		}

		var started = Task.Run(read);
		slot = new Entry<T>(web, now, started);
		return started;
	}

	private sealed record Entry<T>(Uri Web, DateTimeOffset At, Task<T> Read);
}
