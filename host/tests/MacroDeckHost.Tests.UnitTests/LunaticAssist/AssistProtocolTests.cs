using MacroDeckHost.Integrations.LunaticAssist.Models;
using MacroDeckHost.Integrations.LunaticAssist.Protocol;

namespace MacroDeckHost.Tests.UnitTests.LunaticAssist;

public class AssistProtocolTests
{
	private const string Full = """
		{"version":1,"state":"waiting","unanswered":2,
		"last":{"conversationId":"c-1","summary":"Sigo?","content":"Termine la etapa 3",
		"suggestions":["Segui","Ver resumen","Despues","Otra"],"ts":"2026-11-28T15:41:00Z"}}
		""";

	[Test]
	public void ParseDeck_ReadsEveryField()
	{
		var deck = AssistProtocol.ParseDeck(Full);

		Assert.That(deck, Is.Not.Null);
		Assert.That(deck!.State, Is.EqualTo(AssistState.Waiting));
		Assert.That(deck.Unanswered, Is.EqualTo(2));
		Assert.That(deck.Last, Is.Not.Null);
		Assert.That(deck.Last!.ConversationId, Is.EqualTo("c-1"));
		Assert.That(deck.Last.Summary, Is.EqualTo("Sigo?"));
		Assert.That(deck.Last.Content, Is.EqualTo("Termine la etapa 3"));
		Assert.That(deck.Last.Suggestions, Is.EqualTo(new[] { "Segui", "Ver resumen", "Despues" }));
		Assert.That(deck.Last.Timestamp, Is.EqualTo(new DateTimeOffset(2026, 11, 28, 15, 41, 0, TimeSpan.Zero)));
	}

	[TestCase("thinking", "Thinking")]
	[TestCase("idle", "Idle")]
	[TestCase("error", "Error")]
	public void ParseDeck_ReadsEachServerState(string wire, string expected)
	{
		var deck = AssistProtocol.ParseDeck($$"""{"version":1,"state":"{{wire}}","unanswered":0}""");

		Assert.That(deck?.State, Is.EqualTo(Enum.Parse<AssistState>(expected)));
	}

	[TestCase("""{"version":2,"state":"idle","unanswered":0}""")]
	[TestCase("""{"state":"idle","unanswered":0}""")]
	[TestCase("""{"version":"1","state":"idle","unanswered":0}""")]
	public void ParseDeck_RejectsAnUnknownOrMissingVersion(string json)
	{
		Assert.That(AssistProtocol.ParseDeck(json), Is.Null);
	}

	[TestCase("""{"version":1,"unanswered":0}""")]
	[TestCase("""{"version":1,"state":"sleeping","unanswered":0}""")]
	[TestCase("""[]""")]
	[TestCase("""not json""")]
	[TestCase("")]
	public void ParseDeck_RejectsAMissingOrUnknownStateAndBadJson(string json)
	{
		Assert.That(AssistProtocol.ParseDeck(json), Is.Null);
	}

	[Test]
	public void ParseDeck_DefaultsMissingOptionalFields()
	{
		var deck = AssistProtocol.ParseDeck("""{"version":1,"state":"idle"}""");

		Assert.That(deck, Is.Not.Null);
		Assert.That(deck!.Unanswered, Is.EqualTo(0));
		Assert.That(deck.Last, Is.Null);
	}

	[Test]
	public void ParseDeck_ToleratesAPartialLast()
	{
		var deck = AssistProtocol.ParseDeck("""
			{"version":1,"state":"waiting","unanswered":-3,
			"last":{"summary":"Hola","suggestions":["", 5, "Dale"],"ts":"ayer"}}
			""");

		Assert.That(deck, Is.Not.Null);
		Assert.That(deck!.Unanswered, Is.EqualTo(0));
		Assert.That(deck.Last!.ConversationId, Is.Null);
		Assert.That(deck.Last.Summary, Is.EqualTo("Hola"));
		Assert.That(deck.Last.Content, Is.Null);
		Assert.That(deck.Last.Suggestions, Is.EqualTo(new[] { "Dale" }));
		Assert.That(deck.Last.Timestamp, Is.Null);
	}

	[Test]
	public void ParseDeck_ReadsTheOptionalConversationTitle()
	{
		var deck = AssistProtocol.ParseDeck("""
			{"version":1,"state":"waiting","unanswered":1,
			"last":{"conversationId":"c-1","title":"VelaGo Help","summary":"Hola"}}
			""");

		Assert.That(deck!.Last!.Title, Is.EqualTo("VelaGo Help"));
	}

	// The format before the field existed, and a field of the wrong type, both read as no title.
	[TestCase("""{"summary":"Hola"}""")]
	[TestCase("""{"summary":"Hola","title":null}""")]
	[TestCase("""{"summary":"Hola","title":7}""")]
	[TestCase("""{"summary":"Hola","title":{"a":1}}""")]
	[TestCase("""{"summary":"Hola","title":["x"]}""")]
	public void ParseDeck_ReadsNoTitle_WhenItIsMissingOrNotAString(string last)
	{
		var deck = AssistProtocol.ParseDeck($$"""{"version":1,"state":"waiting","unanswered":1,"last":{{last}}}""");

		Assert.That(deck!.Last!.Title, Is.Null);
		Assert.That(deck.Last.Summary, Is.EqualTo("Hola"));
	}

	[Test]
	public void ReadEvents_YieldsEachEventNameOnItsBlankLine()
	{
		var names = AssistSse.ReadEvents(
			": keepalive\n\nevent: deck\ndata: {}\n\ndata: plain\n\nevent: chat-updated\r\ndata: x\r\n\r\nevent: deck\n");

		Assert.That(names, Is.EqualTo(new[] { "deck", "message", "chat-updated" }));
	}

	[TestCase(1, 5)]
	[TestCase(2, 10)]
	[TestCase(3, 20)]
	[TestCase(4, 40)]
	[TestCase(5, 60)]
	[TestCase(50, 60)]
	public void Backoff_GrowsFromFiveSecondsToAMinute(int failures, int seconds)
	{
		Assert.That(AssistBackoff.Delay(failures), Is.EqualTo(TimeSpan.FromSeconds(seconds)));
	}
}
