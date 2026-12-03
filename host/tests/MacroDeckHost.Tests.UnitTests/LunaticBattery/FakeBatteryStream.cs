using System.Text;
using System.Threading.Channels;

namespace MacroDeckHost.Tests.UnitTests.LunaticBattery;

// Stands in for the "lunatic-battery" pipe: the test pushes lines, the client reads them, and it records what
// the client wrote, how many reads were pending at once and whether it was disposed.
internal sealed class FakeBatteryStream : Stream
{
	private readonly Channel<byte[]> _incoming = Channel.CreateUnbounded<byte[]>();
	private readonly MemoryStream _written = new();
	private readonly Lock _sync = new();

	private byte[] _pending = [];
	private int _offset;
	private int _reads;
	private int _maxReads;

	public bool IsDisposed { get; private set; }

	public int PendingReads => Volatile.Read(ref _reads);

	public int MaxConcurrentReads => Volatile.Read(ref _maxReads);

	public string Written
	{
		get
		{
			lock (_sync)
			{
				return Encoding.UTF8.GetString(_written.ToArray());
			}
		}
	}

	public override bool CanRead => true;
	public override bool CanSeek => false;
	public override bool CanWrite => true;
	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	public void Push(string line)
	{
		_incoming.Writer.TryWrite(Encoding.UTF8.GetBytes(line + "\n"));
	}

	// Bytes exactly as given, with no line break added.
	public void PushRaw(string text)
	{
		_incoming.Writer.TryWrite(Encoding.UTF8.GetBytes(text));
	}

	// The server went away: the next read returns 0.
	public void End()
	{
		_incoming.Writer.TryComplete();
	}

	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		var now = Interlocked.Increment(ref _reads);
		UpdateMax(now);
		try
		{
			if (_offset >= _pending.Length)
			{
				if (!await _incoming.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false)
					|| !_incoming.Reader.TryRead(out var next))
				{
					return 0;
				}

				_pending = next;
				_offset = 0;
			}

			var count = Math.Min(buffer.Length, _pending.Length - _offset);
			_pending.AsMemory(_offset, count).CopyTo(buffer);
			_offset += count;
			return count;
		}
		finally
		{
			Interlocked.Decrement(ref _reads);
		}
	}

	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
	{
		return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
	}

	public override int Read(byte[] buffer, int offset, int count)
	{
		throw new NotSupportedException("The client must read asynchronously.");
	}

	public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
	{
		lock (_sync)
		{
			_written.Write(buffer.Span);
		}

		return ValueTask.CompletedTask;
	}

	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
	{
		return WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
	}

	public override void Write(byte[] buffer, int offset, int count)
	{
		lock (_sync)
		{
			_written.Write(buffer, offset, count);
		}
	}

	public override void Flush()
	{
	}

	public override Task FlushAsync(CancellationToken cancellationToken)
	{
		return Task.CompletedTask;
	}

	public override long Seek(long offset, SeekOrigin origin)
	{
		throw new NotSupportedException();
	}

	public override void SetLength(long value)
	{
		throw new NotSupportedException();
	}

	protected override void Dispose(bool disposing)
	{
		IsDisposed = true;
		_incoming.Writer.TryComplete();
		base.Dispose(disposing);
	}

	private void UpdateMax(int now)
	{
		int seen;
		do
		{
			seen = Volatile.Read(ref _maxReads);
			if (now <= seen)
			{
				return;
			}
		}
		while (Interlocked.CompareExchange(ref _maxReads, now, seen) != seen);
	}
}

// Hands the client one stream per connection, or fails while "Lunatic Battery is not open".
internal sealed class FakeBatteryPipe
{
	private readonly Lock _sync = new();
	private readonly List<FakeBatteryStream> _opened = [];
	private readonly List<string> _names = [];

	public bool Offline { get; set; }

	public IReadOnlyList<FakeBatteryStream> Opened
	{
		get
		{
			lock (_sync)
			{
				return [.. _opened];
			}
		}
	}

	public IReadOnlyList<string> Names
	{
		get
		{
			lock (_sync)
			{
				return [.. _names];
			}
		}
	}

	public FakeBatteryStream? Last => Opened is { Count: > 0 } opened ? opened[^1] : null;

	public Task<Stream> OpenAsync(string name, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		lock (_sync)
		{
			_names.Add(name);
			if (Offline)
			{
				return Task.FromException<Stream>(new TimeoutException("No pipe."));
			}

			var stream = new FakeBatteryStream();
			_opened.Add(stream);
			return Task.FromResult<Stream>(stream);
		}
	}
}
