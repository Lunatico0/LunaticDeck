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

// What GET /api/deck answers, already checked. Recent holds up to five incoming messages, newest first, when the
// server sends them; null when it does not.
internal sealed record AssistDeck(
	AssistState State,
	int Unanswered,
	AssistLast? Last,
	IReadOnlyList<AssistLast>? Recent = null)
{
	public static readonly AssistDeck Off = new(AssistState.Off, 0, null);

	// What the widget can page through: Recent, or just Last when the server sends no usable Recent.
	public IReadOnlyList<AssistLast> Messages
		=> Recent is { Count: > 0 } ? Recent : Last is { } last ? [last] : [];
}
