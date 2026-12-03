using System.Net;
using System.Text;
using System.Threading.Channels;

namespace MacroDeckHost.Tests.UnitTests.LunaticAssist;

// Answers Lunatic Assist requests from memory and records each one, so no test touches the real server.
// GET /api/events returns a stream the test writes to and ends at will.
internal sealed class FakeAssistHandler : HttpMessageHandler
{
	public const string Base = "http://127.0.0.1:4521/";

	public const string WaitingDeck = """
		{"version":1,"state":"waiting","unanswered":2,
		"last":{"conversationId":"c-1","summary":"Sigo con el host?","content":"Termine la etapa 3",
		"suggestions":["Segui","Ver resumen","Despues"],"ts":"2026-11-28T15:41:00Z"}}
		""";

	private readonly Lock _lock = new();
	private readonly List<string> _requests = [];
	private readonly List<string> _bodies = [];
	private EventStream? _events;

	public string Deck { get; set; } = WaitingDeck;

	// When set, every request fails as if nothing were listening.
	public bool Offline { get; set; }

	public HttpStatusCode SendStatus { get; set; } = HttpStatusCode.OK;

	public IReadOnlyList<string> Requests
	{
		get
		{
			lock (_lock)
			{
				return [.. _requests];
			}
		}
	}

	public IReadOnlyList<string> Bodies
	{
		get
		{
			lock (_lock)
			{
				return [.. _bodies];
			}
		}
	}

	public int Count(string request)
	{
		return Requests.Count(r => r == request);
	}

	public bool HasOpenStream
	{
		get
		{
			lock (_lock)
			{
				return _events is { IsEnded: false };
			}
		}
	}

	public void Push(string text)
	{
		lock (_lock)
		{
			_events?.Write(text);
		}
	}

	public void EndStream()
	{
		lock (_lock)
		{
			_events?.End();
		}
	}

	protected override async Task<HttpResponseMessage> SendAsync(
		HttpRequestMessage request,
		CancellationToken cancellationToken)
	{
		var uri = request.RequestUri!.AbsoluteUri;
		var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
		lock (_lock)
		{
			_requests.Add($"{request.Method} {uri}");
			if (body is not null)
			{
				_bodies.Add(body);
			}
		}

		if (Offline)
		{
			throw new HttpRequestException("connection refused");
		}

		if (request.Method == HttpMethod.Get && uri == Base + "api/events")
		{
			var stream = new EventStream();
			lock (_lock)
			{
				_events = stream;
			}

			var content = new StreamContent(stream);
			content.Headers.ContentType = new("text/event-stream");
			return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
		}

		if (request.Method == HttpMethod.Get && uri == Base + "api/deck")
		{
			return new HttpResponseMessage(HttpStatusCode.OK)
			{
				Content = new StringContent(Deck, Encoding.UTF8, "application/json")
			};
		}

		if (request.Method == HttpMethod.Post && uri.StartsWith(Base + "api/chat/", StringComparison.Ordinal))
		{
			return new HttpResponseMessage(SendStatus) { Content = new StringContent("streaming") };
		}

		return new HttpResponseMessage(HttpStatusCode.NotFound);
	}

	// A read-only stream fed by the test. A read waits until the test writes or ends it, or is cancelled.
	private sealed class EventStream : Stream
	{
		private readonly Channel<byte[]> _chunks = Channel.CreateUnbounded<byte[]>();
		private byte[] _current = [];
		private int _offset;

		public bool IsEnded { get; private set; }

		public override bool CanRead => true;
		public override bool CanSeek => false;
		public override bool CanWrite => false;
		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public void Write(string text)
		{
			_chunks.Writer.TryWrite(Encoding.UTF8.GetBytes(text));
		}

		public void End()
		{
			IsEnded = true;
			_chunks.Writer.TryComplete();
		}

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			while (_offset == _current.Length)
			{
				if (!await _chunks.Reader.WaitToReadAsync(cancellationToken))
				{
					return 0;
				}

				if (_chunks.Reader.TryRead(out var next))
				{
					_current = next;
					_offset = 0;
				}
			}

			var count = Math.Min(buffer.Length, _current.Length - _offset);
			_current.AsMemory(_offset, count).CopyTo(buffer);
			_offset += count;
			return count;
		}

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
		{
			return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			return ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();
		}

		public override void Flush()
		{
		}

		public override long Seek(long offset, SeekOrigin origin)
		{
			throw new NotSupportedException();
		}

		public override void SetLength(long value)
		{
			throw new NotSupportedException();
		}

		public override void Write(byte[] buffer, int offset, int count)
		{
			throw new NotSupportedException();
		}

		protected override void Dispose(bool disposing)
		{
			IsEnded = true;
			_chunks.Writer.TryComplete();
			base.Dispose(disposing);
		}
	}
}
