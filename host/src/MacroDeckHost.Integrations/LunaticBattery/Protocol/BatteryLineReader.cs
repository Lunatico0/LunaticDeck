using System.Buffers;
using System.Text;

namespace MacroDeckHost.Integrations.LunaticBattery.Protocol;

// Reads the pipe one line at a time without ever holding more than MaxLineBytes of a line. A real snapshot is
// under 2 KiB; a line that grows past the cap with no line break throws, so the caller can end the connection
// instead of letting it grow for as long as the host runs. One pending read at a time, no timer.
internal sealed class BatteryLineReader
{
	public const int MaxLineBytes = 64 * 1024;

	private static readonly UTF8Encoding Utf8 = new(false);

	private readonly Stream _stream;
	private readonly int _maxLineBytes;
	private readonly byte[] _buffer = new byte[4096];
	private readonly ArrayBufferWriter<byte> _line = new();
	private int _start;
	private int _end;

	public BatteryLineReader(Stream stream, int maxLineBytes = MaxLineBytes)
	{
		ArgumentNullException.ThrowIfNull(stream);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLineBytes);

		_stream = stream;
		_maxLineBytes = maxLineBytes;
	}

	// The next line without its line break, or null once the pipe closes. Throws BatteryLineTooLongException when a
	// line passes the cap; nothing of that line is returned.
	public async Task<string?> ReadLineAsync(CancellationToken cancellationToken)
	{
		_line.ResetWrittenCount();
		while (true)
		{
			if (_start == _end)
			{
				_start = 0;
				_end = await _stream.ReadAsync(_buffer, cancellationToken).ConfigureAwait(false);
				if (_end == 0)
				{
					return _line.WrittenCount > 0 ? Decode() : null;
				}
			}

			var available = _buffer.AsSpan(_start, _end - _start);
			var newline = available.IndexOf((byte)'\n');
			var take = newline >= 0 ? newline : available.Length;
			if (_line.WrittenCount + take > _maxLineBytes)
			{
				_line.ResetWrittenCount();
				throw new BatteryLineTooLongException(_maxLineBytes);
			}

			_line.Write(available[..take]);
			if (newline >= 0)
			{
				_start += take + 1;
				return Decode();
			}

			_start = _end;
		}
	}

	private string Decode()
	{
		var bytes = _line.WrittenSpan;
		if (bytes.Length > 0 && bytes[^1] == (byte)'\r')
		{
			bytes = bytes[..^1];
		}

		return Utf8.GetString(bytes);
	}
}

internal sealed class BatteryLineTooLongException(int maxLineBytes)
	: IOException($"A Lunatic Battery line passed {maxLineBytes} bytes without a line break.");
