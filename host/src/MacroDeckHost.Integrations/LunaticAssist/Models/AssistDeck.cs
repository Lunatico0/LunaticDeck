namespace MacroDeckHost.Integrations.LunaticAssist.Models;

// The four states the server sends, plus Off: the server does not answer.
internal enum AssistState
{
	Waiting,
	Thinking,
	Idle,
	Error,
	Off
}

// The last assistant message the server reports. Every field may be missing on the wire.
internal sealed record AssistLast(
	string? ConversationId,
	string? Summary,
	string? Content,
	IReadOnlyList<string> Suggestions,
	DateTimeOffset? Timestamp,
	string? Title = null);

// What GET /api/deck answers, already checked.
internal sealed record AssistDeck(AssistState State, int Unanswered, AssistLast? Last)
{
	public static readonly AssistDeck Off = new(AssistState.Off, 0, null);
}
