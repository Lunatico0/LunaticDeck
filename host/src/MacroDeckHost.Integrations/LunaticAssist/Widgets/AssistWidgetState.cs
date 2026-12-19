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

	public bool IsOff => State == AssistState.Off;

	// Idle means nothing is waiting, so it never shows a count.
	public bool ShowsBadge => State is AssistState.Waiting or AssistState.Thinking && Unanswered > 0;

	public bool Equals(AssistWidgetState? other)
	{
		return other is not null
			&& State == other.State
			&& Unanswered == other.Unanswered
			&& Summary == other.Summary
			&& Title == other.Title
			&& LastTime == other.LastTime
			&& Suggestions.SequenceEqual(other.Suggestions);
	}

	public override int GetHashCode()
	{
		return HashCode.Combine(State, Unanswered, Summary, LastTime, Suggestions.Count);
	}
}

internal static class AssistWidgetStateResolver
{
	public static AssistWidgetState Resolve(AssistDeck deck, TimeZoneInfo zone)
	{
		ArgumentNullException.ThrowIfNull(deck);
		ArgumentNullException.ThrowIfNull(zone);

		if (deck.State is AssistState.Off or AssistState.Error)
		{
			return new AssistWidgetState();
		}

		return new AssistWidgetState
		{
			State = deck.State,
			Unanswered = deck.Unanswered,
			Summary = deck.Last?.Summary,
			Title = deck.Last?.Title?.Trim() is { Length: > 0 } title ? title : null,
			Suggestions = deck.Last?.Suggestions ?? [],
			LastTime = deck.Last?.Timestamp is { } at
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
