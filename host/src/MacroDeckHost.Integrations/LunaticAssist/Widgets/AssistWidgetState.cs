using System.Globalization;
using MacroDeckHost.Integrations.LunaticAssist.Actions;
using MacroDeckHost.Integrations.LunaticAssist.Models;

namespace MacroDeckHost.Integrations.LunaticAssist.Widgets;

// What the widget reads: the deck the integration follows, plus the event raised when it changes.
internal interface IAssistDeckSource : IAssistReplyTarget
{
	event EventHandler? Changed;
}

// The deck as the widget draws it. Error looks exactly like Off: the widget only tells whether the server
// answers.
internal sealed record AssistWidgetState
{
	public AssistState State { get; init; } = AssistState.Off;

	public int Unanswered { get; init; }

	public string? Summary { get; init; }

	// The conversation's title; null when the server sends none or an empty one.
	public string? Title { get; init; }

	public IReadOnlyList<string> Suggestions { get; init; } = [];

	// When the last message arrived, as HH:mm in the PC's time zone.
	public string? LastTime { get; init; }

	// The conversation of the visible message: a quick reply goes there.
	public string? ConversationId { get; init; }

	// Which of the Count messages is visible (0 is the newest) and how many the widget can page through.
	public int Index { get; init; }

	public int Count { get; init; }

	public bool IsOff => State == AssistState.Off;

	// One message has nothing to swipe to, so it draws no indicator.
	public bool ShowsPosition => Count > 1;

	// Idle means nothing is waiting, so it never shows a count.
	public bool ShowsBadge => State is AssistState.Waiting or AssistState.Thinking && Unanswered > 0;

	public bool Equals(AssistWidgetState? other)
	{
		return other is not null
			&& State == other.State
			&& Unanswered == other.Unanswered
			&& Summary == other.Summary
			&& Title == other.Title
			&& ConversationId == other.ConversationId
			&& Index == other.Index
			&& Count == other.Count
			&& LastTime == other.LastTime
			&& Suggestions.SequenceEqual(other.Suggestions);
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(State, Unanswered, Summary, LastTime, Suggestions.Count, Index, Count);
	}
}

internal static class AssistWidgetStateResolver
{
	public static AssistWidgetState Resolve(AssistDeck deck, TimeZoneInfo zone, int index = 0)
	{
		ArgumentNullException.ThrowIfNull(deck);
		ArgumentNullException.ThrowIfNull(zone);

		if (deck.State is AssistState.Off or AssistState.Error)
		{
			return new AssistWidgetState();
		}

		var messages = deck.Messages;
		var visible = Math.Clamp(index, 0, Math.Max(0, messages.Count - 1));
		var message = messages.Count > 0 ? messages[visible] : null;

		return new AssistWidgetState
		{
			State = deck.State,
			Unanswered = deck.Unanswered,
			Summary = message?.Summary,
			Title = message?.Title?.Trim() is { Length: > 0 } title ? title : null,
			Suggestions = message?.Suggestions ?? [],
			ConversationId = message?.ConversationId,
			Index = visible,
			Count = messages.Count,
			LastTime = message?.Timestamp is { } at
				? TimeZoneInfo.ConvertTime(at, zone).ToString("HH:mm", CultureInfo.InvariantCulture)
				: null
		};
	}

	// What the preview shows when no server is around.
	public static AssistWidgetState Sample()
	{
		return new AssistWidgetState { State = AssistState.Idle, LastTime = "09:41" };
	}
}
