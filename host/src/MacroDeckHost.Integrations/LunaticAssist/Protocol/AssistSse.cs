using System.Runtime.CompilerServices;
using System.Text;

namespace MacroDeckHost.Integrations.LunaticAssist.Protocol;

// A server-sent events reader that only keeps the event names: the deck re-reads /api/deck on "deck" and
// never needs the data lines. An event with no "event:" line is named "message", as the SSE spec says.
internal static class AssistSse
{
	public const string DefaultEvent = "message";

	public static async IAsyncEnumerable<string> ReadEventsAsync(
		Stream stream,
		[EnumeratorCancellation] CancellationToken cancellationToken)
	{
		using var reader = new StreamReader(stream, Encoding.UTF8, false, 1024, leaveOpen: true);
		var parser = new Parser();
		while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
		{
			if (parser.Feed(line) is { } name)
			{
				yield return name;
			}
		}
	}

	public static IReadOnlyList<string> ReadEvents(string text)
	{
		List<string> names = [];
		var parser = new Parser();
		using var reader = new StringReader(text);
		while (reader.ReadLine() is { } line)
		{
			if (parser.Feed(line) is { } name)
			{
				names.Add(name);
			}
		}

		return names;
	}

	private sealed class Parser
	{
		private string? _name;
		private bool _hasData;

		// Returns the event name when a blank line closes an event. Lenient on purpose: a named event without
		// a data line still counts, so a bare "event: deck" is never missed.
		public string? Feed(string line)
		{
			if (line.Length == 0)
			{
				var name = _name ?? (_hasData ? DefaultEvent : null);
				_name = null;
				_hasData = false;
				return name;
			}

			if (line[0] == ':')
			{
				return null;
			}

			var colon = line.IndexOf(':');
			var field = colon < 0 ? line : line[..colon];
			var value = colon < 0 ? string.Empty : line[(colon + 1)..];
			if (value.StartsWith(' '))
			{
				value = value[1..];
			}

			switch (field)
			{
				case "event":
					_name = value;
					break;
				case "data":
					_hasData = true;
					break;
			}

			return null;
		}
	}
}
