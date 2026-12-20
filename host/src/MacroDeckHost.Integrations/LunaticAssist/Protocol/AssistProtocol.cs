using System.Globalization;
using System.Text.Json;
using MacroDeckHost.Integrations.LunaticAssist.Models;

namespace MacroDeckHost.Integrations.LunaticAssist.Protocol;

// Reads GET /api/deck defensively: a version other than 1 or an unknown state gives null, and every other
// field falls back to an empty value instead of failing.
internal static class AssistProtocol
{
	public const int Version = 1;
	public const int MaxSuggestions = 3;
	public const int MaxRecent = 5;

	public static AssistDeck? ParseDeck(string json)
	{
		try
		{
			using var document = JsonDocument.Parse(json);
			return ReadDeck(document.RootElement);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static AssistDeck? ReadDeck(JsonElement root)
	{
		if (root.ValueKind != JsonValueKind.Object ||
			!root.TryGetProperty("version", out var version) ||
			version.ValueKind != JsonValueKind.Number ||
			!version.TryGetInt32(out var number) ||
			number != Version)
		{
			return null;
		}

		if (ReadState(root) is not { } state)
		{
			return null;
		}

		var unanswered = root.TryGetProperty("unanswered", out var count) &&
			count.ValueKind == JsonValueKind.Number &&
			count.TryGetInt32(out var value)
				? Math.Max(0, value)
				: 0;

		var last = root.TryGetProperty("last", out var element) && element.ValueKind == JsonValueKind.Object
			? ReadLast(element)
			: null;

		return new AssistDeck(state, unanswered, last, ReadRecent(root));
	}

	// "recent" is optional and read the tolerant way: anything that is not an array of message objects with
	// something to show is skipped, and null means the widget falls back to "last".
	private static List<AssistLast>? ReadRecent(JsonElement root)
	{
		if (!root.TryGetProperty("recent", out var list) || list.ValueKind != JsonValueKind.Array)
		{
			return null;
		}

		List<AssistLast> messages = [];
		foreach (var item in list.EnumerateArray())
		{
			if (messages.Count == MaxRecent)
			{
				break;
			}

			if (item.ValueKind == JsonValueKind.Object && ReadLast(item) is { } message && HasContent(message))
			{
				messages.Add(message);
			}
		}

		return messages.Count > 0 ? messages : null;
	}

	private static bool HasContent(AssistLast message)
	{
		return !string.IsNullOrEmpty(message.ConversationId)
			|| !string.IsNullOrEmpty(message.Summary)
			|| !string.IsNullOrEmpty(message.Content);
	}

	private static AssistState? ReadState(JsonElement root)
	{
		var wire = root.TryGetProperty("state", out var state) && state.ValueKind == JsonValueKind.String
			? state.GetString()
			: null;

		return wire switch
		{
			"waiting" => AssistState.Waiting,
			"thinking" => AssistState.Thinking,
			"idle" => AssistState.Idle,
			"error" => AssistState.Error,
			_ => null
		};
	}

	private static AssistLast ReadLast(JsonElement last)
	{
		List<string> suggestions = [];
		if (last.TryGetProperty("suggestions", out var list) && list.ValueKind == JsonValueKind.Array)
		{
			foreach (var item in list.EnumerateArray())
			{
				if (suggestions.Count == MaxSuggestions)
				{
					break;
				}

				if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } text)
				{
					suggestions.Add(text);
				}
			}
		}

		DateTimeOffset? timestamp = null;
		if (Text(last, "ts") is { } ts &&
			DateTimeOffset.TryParse(ts, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
		{
			timestamp = parsed;
		}

		return new AssistLast(
			Text(last, "conversationId"),
			Text(last, "summary"),
			Text(last, "content"),
			suggestions,
			timestamp,
			Text(last, "title"));
	}

	private static string? Text(JsonElement element, string name)
	{
		return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
			? value.GetString()
			: null;
	}
}
