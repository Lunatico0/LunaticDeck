using MacroDeckHost.Integrations.LunaticSonar.Models;

namespace MacroDeckHost.Integrations.LunaticSonar.Protocol;

// Throttles slider writes per channel: the first value goes out at once, then at most one per interval,
// and the last value submitted is always sent. Sends of one channel run in order, never overlapping.
internal sealed class SonarWriteCoalescer : IDisposable
{
	private readonly Func<SonarChannel, double, CancellationToken, Task> _send;
	private readonly TimeProvider _time;
	private readonly TimeSpan _interval;
	private readonly Lock _lock = new();
	private readonly Dictionary<SonarChannel, ChannelState> _channels = [];
	private readonly CancellationTokenSource _cancellation = new();
	private bool _disposed;

	public SonarWriteCoalescer(
		Func<SonarChannel, double, CancellationToken, Task> send,
		TimeProvider time,
		TimeSpan interval)
	{
		_send = send;
		_time = time;
		_interval = interval;
	}

	public void Submit(SonarChannel channel, double level)
	{
		lock (_lock)
		{
			if (_disposed)
			{
				return;
			}

			if (!_channels.TryGetValue(channel, out var state))
			{
				state = new ChannelState();
				_channels[channel] = state;
			}

			if (state.Timer is not null)
			{
				state.Pending = level;
				return;
			}

			var now = _time.GetUtcNow();
			if (state.LastSentAt is not { } lastSent || now >= lastSent + _interval)
			{
				SendLocked(channel, state, level, now);
				return;
			}

			state.Pending = level;
			state.Timer = _time.CreateTimer(_ => Flush(channel), null, lastSent + _interval - now,
				Timeout.InfiniteTimeSpan);
		}
	}

	public Task WhenIdleAsync()
	{
		lock (_lock)
		{
			return Task.WhenAll(_channels.Values.Select(s => s.Tail));
		}
	}

	public void Dispose()
	{
		lock (_lock)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			foreach (var state in _channels.Values)
			{
				state.Timer?.Dispose();
				state.Timer = null;
				state.Pending = null;
			}
		}

		_cancellation.Cancel();
		_cancellation.Dispose();
	}

	private void Flush(SonarChannel channel)
	{
		lock (_lock)
		{
			if (_disposed || !_channels.TryGetValue(channel, out var state))
			{
				return;
			}

			state.Timer?.Dispose();
			state.Timer = null;
			if (state.Pending is { } level)
			{
				state.Pending = null;
				SendLocked(channel, state, level, _time.GetUtcNow());
			}
		}
	}

	private void SendLocked(SonarChannel channel, ChannelState state, double level, DateTimeOffset now)
	{
		state.LastSentAt = now;
		state.Tail = SendAfterAsync(state.Tail, channel, level, _cancellation.Token);
	}

	private async Task SendAfterAsync(Task previous, SonarChannel channel, double level, CancellationToken token)
	{
		await previous.ConfigureAwait(false);
		if (token.IsCancellationRequested)
		{
			return;
		}

		try
		{
			await _send(channel, level, token).ConfigureAwait(false);
		}
		catch (Exception)
		{
			// The sender logs its own failures; one failed write must not block the next one.
		}
	}

	private sealed class ChannelState
	{
		public DateTimeOffset? LastSentAt { get; set; }
		public double? Pending { get; set; }
		public ITimer? Timer { get; set; }
		public Task Tail { get; set; } = Task.CompletedTask;
	}
}
