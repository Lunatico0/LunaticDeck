using System.Net;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.Variables;
using MacroDeckHost.Integrations.LunaticAssist;
using MacroDeckHost.Integrations.LunaticAssist.Models;
using MacroDeckHost.Tests.UnitTests.Delegation;
using MacroDeckHost.Tests.UnitTests.System;

namespace MacroDeckHost.Tests.UnitTests.LunaticAssist;

public class LunaticAssistIntegrationTests
{
	private const string IdleDeck = """
		{"version":1,"state":"idle","unanswered":0,
		"last":{"conversationId":"c-2","summary":"Listo","content":"Listo","suggestions":[],"ts":"2026-11-28T16:00:00Z"}}
		""";

	private const string Events = "GET " + FakeAssistHandler.Base + "api/events";
	private const string DeckRead = "GET " + FakeAssistHandler.Base + "api/deck";

	private static readonly Uri Server = new(FakeAssistHandler.Base);

	private FakeAssistHandler _handler = null!;
	private FakeTimeProvider _time = null!;
	private RecordingVariableApi _api = null!;
	private LunaticAssistIntegration _assist = null!;

	[SetUp]
	public void SetUp()
	{
		_handler = new FakeAssistHandler();
		_time = new FakeTimeProvider();
		_api = new RecordingVariableApi();
		_assist = new LunaticAssistIntegration(() => _handler, _time);
	}

	[TearDown]
	public async Task TearDown()
	{
		await _assist.StopAsync();
		_assist.Dispose();
		_handler.Dispose();
	}

	[Test]
	public async Task Start_OpensTheStreamAndReadsTheDeck()
	{
		await StartAsync();

		await Eventually(() => _assist.Current.State == AssistState.Waiting);
		Assert.That(_handler.Count(Events), Is.EqualTo(1));
		Assert.That(_handler.Count(DeckRead), Is.EqualTo(1));
		Assert.That(_assist.Current.Unanswered, Is.EqualTo(2));
	}

	[Test]
	public async Task DeckEvent_ReadsTheDeckAgain_OtherEventsDoNot()
	{
		await StartAsync();
		await Eventually(() => _assist.Current.State == AssistState.Waiting);

		_handler.Deck = IdleDeck;
		_handler.Push("event: chat-updated\ndata: {}\n\n");
		_handler.Push("event: deck\ndata: {}\n\n");

		await Eventually(() => _assist.Current.State == AssistState.Idle);
		Assert.That(_handler.Count(DeckRead), Is.EqualTo(2));
		Assert.That(_handler.Count(Events), Is.EqualTo(1));
	}

	[Test]
	public async Task WhileTheStreamIsAlive_NothingPolls()
	{
		await StartAsync();
		await Eventually(() => _assist.Current.State == AssistState.Waiting);

		_time.Advance(TimeSpan.FromMinutes(10));
		await Task.Delay(50);

		Assert.That(_handler.Requests, Has.Count.EqualTo(2));
		Assert.That(_time.ActiveTimerCount, Is.EqualTo(0));
	}

	[Test]
	public async Task Offline_ShowsOffAndRetriesWithAGrowingWait()
	{
		_handler.Offline = true;
		await StartAsync();

		await Eventually(() => _time.ActiveDueTimes.SequenceEqual([_time.Now + TimeSpan.FromSeconds(5)]));
		Assert.That(_assist.Current.State, Is.EqualTo(AssistState.Off));

		_time.Advance(TimeSpan.FromSeconds(5));
		await Eventually(() => _time.ActiveDueTimes.SequenceEqual([_time.Now + TimeSpan.FromSeconds(10)]));

		_time.Advance(TimeSpan.FromSeconds(10));
		await Eventually(() => _time.ActiveDueTimes.SequenceEqual([_time.Now + TimeSpan.FromSeconds(20)]));
		Assert.That(_handler.Count(Events), Is.EqualTo(3));
	}

	[Test]
	public async Task StreamDrop_ShowsOffThenReconnects()
	{
		await StartAsync();
		await Eventually(() => _assist.Current.State == AssistState.Waiting);

		_handler.EndStream();

		await Eventually(() => _time.ActiveDueTimes.SequenceEqual([_time.Now + TimeSpan.FromSeconds(5)]));
		Assert.That(_assist.Current.State, Is.EqualTo(AssistState.Off));

		_time.Advance(TimeSpan.FromSeconds(5));
		await Eventually(() => _assist.Current.State == AssistState.Waiting);
		Assert.That(_handler.Count(Events), Is.EqualTo(2));
		Assert.That(_handler.Count(DeckRead), Is.EqualTo(2));
	}

	[Test]
	public async Task Recovery_ResetsTheWait()
	{
		_handler.Offline = true;
		await StartAsync();
		await Eventually(() => _time.ActiveDueTimes.SequenceEqual([_time.Now + TimeSpan.FromSeconds(5)]));
		_time.Advance(TimeSpan.FromSeconds(5));
		await Eventually(() => _time.ActiveDueTimes.SequenceEqual([_time.Now + TimeSpan.FromSeconds(10)]));

		_handler.Offline = false;
		_time.Advance(TimeSpan.FromSeconds(10));
		await Eventually(() => _assist.Current.State == AssistState.Waiting);

		_handler.EndStream();
		await Eventually(() => _time.ActiveDueTimes.SequenceEqual([_time.Now + TimeSpan.FromSeconds(5)]));
	}

	[Test]
	public async Task UnknownDeckVersion_CountsAsNoAnswer()
	{
		_handler.Deck = """{"version":9,"state":"idle","unanswered":0}""";
		await StartAsync();

		await Eventually(() => _time.ActiveDueTimes.SequenceEqual([_time.Now + TimeSpan.FromSeconds(5)]));
		Assert.That(_assist.Current.State, Is.EqualTo(AssistState.Off));
		Assert.That(_handler.HasOpenStream, Is.False);
	}

	[Test]
	public async Task Stop_ClosesTheStreamAndLeavesNoTimer()
	{
		await StartAsync();
		await Eventually(() => _assist.Current.State == AssistState.Waiting);

		await _assist.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));

		Assert.That(_handler.HasOpenStream, Is.False);
		Assert.That(_time.ActiveTimerCount, Is.EqualTo(0));
	}

	[Test]
	public async Task Stop_DuringTheWait_LeavesNoTimer()
	{
		_handler.Offline = true;
		await StartAsync();
		await Eventually(() => _time.ActiveTimerCount == 1);

		await _assist.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));

		Assert.That(_time.ActiveTimerCount, Is.EqualTo(0));
	}

	[Test]
	public void Variables_AreTheThreeFromTheSpec()
	{
		Assert.That(_assist.Variables.Select(v => v.Name), Is.EqualTo(new[]
		{
			"lunatic_assist_state", "lunatic_assist_unanswered", "lunatic_assist_last_summary"
		}));
		Assert.That(_assist.Variables.Select(v => v.Type), Is.EqualTo(new[]
		{
			VariableType.Text, VariableType.Numeric, VariableType.Text
		}));
	}

	[Test]
	public async Task Variables_ReadTheDeckAndRefreshWhenItChanges()
	{
		await StartAsync();
		await Eventually(() => _api.DefinitionRefreshes.Count > 0);

		Assert.That(await Read("lunatic-assist-state"), Is.EqualTo("waiting"));
		Assert.That(await Read("lunatic-assist-unanswered"), Is.EqualTo(2));
		Assert.That(await Read("lunatic-assist-last-summary"), Is.EqualTo("Sigo con el host?"));
		Assert.That(_api.DefinitionRefreshes, Is.SupersetOf(new[]
		{
			"lunatic-assist-state", "lunatic-assist-unanswered", "lunatic-assist-last-summary"
		}));
	}

	[Test]
	public async Task Variables_WhenOff_ReadOffZeroAndEmpty()
	{
		_handler.Offline = true;
		await StartAsync();
		await Eventually(() => _time.ActiveTimerCount == 1);

		Assert.That(await Read("lunatic-assist-state"), Is.EqualTo("off"));
		Assert.That(await Read("lunatic-assist-unanswered"), Is.EqualTo(0));
		Assert.That(await Read("lunatic-assist-last-summary"), Is.EqualTo(string.Empty));
	}

	[Test]
	public async Task Variables_UnknownId_IsUnavailable()
	{
		var reading = await _assist.ReadAsync("nope");

		Assert.That(reading, Is.EqualTo(VariableReading.Unavailable));
	}

	[Test]
	public async Task Reply_FixedText_PostsItToTheLastConversation()
	{
		await StartAsync();
		await Eventually(() => _assist.Current.State == AssistState.Waiting);

		var result = await Execute(new() { ["source"] = "fixed", ["text"] = "Dale" });

		Assert.That(result.Status, Is.EqualTo(ActionResultStatus.Succeeded));
		Assert.That(_handler.Count("POST " + FakeAssistHandler.Base + "api/chat/c-1/send"), Is.EqualTo(1));
		Assert.That(_handler.Bodies, Is.EqualTo(new[] { """{"text":"Dale","from":"deck"}""" }));
	}

	[Test]
	public async Task Reply_FirstSuggestion_PostsTheFirstSuggestion()
	{
		await StartAsync();
		await Eventually(() => _assist.Current.State == AssistState.Waiting);

		var result = await Execute(new() { ["source"] = "first-suggestion" });

		Assert.That(result.Status, Is.EqualTo(ActionResultStatus.Succeeded));
		Assert.That(_handler.Bodies, Is.EqualTo(new[] { """{"text":"Segui","from":"deck"}""" }));
	}

	[Test]
	public async Task Reply_FirstSuggestion_WithoutOne_FailsWithoutPosting()
	{
		_handler.Deck = IdleDeck;
		await StartAsync();
		await Eventually(() => _assist.Current.State == AssistState.Idle);

		var result = await Execute(new() { ["source"] = "first-suggestion" });

		Assert.That(result.ErrorCode, Is.EqualTo(ActionErrorCodes.Unavailable));
		Assert.That(_handler.Bodies, Is.Empty);
	}

	[Test]
	public async Task Reply_EmptyFixedText_IsAnInvalidParameter()
	{
		await StartAsync();
		await Eventually(() => _assist.Current.State == AssistState.Waiting);

		var result = await Execute(new() { ["source"] = "fixed", ["text"] = "  " });

		Assert.That(result.ErrorCode, Is.EqualTo(ActionErrorCodes.InvalidParameter));
		Assert.That(_handler.Bodies, Is.Empty);
	}

	[Test]
	public async Task Reply_WhenOff_IsNotConnected()
	{
		_handler.Offline = true;
		await StartAsync();
		await Eventually(() => _time.ActiveTimerCount == 1);

		var result = await Execute(new() { ["source"] = "fixed", ["text"] = "Dale" });

		Assert.That(result.ErrorCode, Is.EqualTo(ActionErrorCodes.NotConnected));
	}

	[Test]
	public async Task Reply_ServerRefuses_IsAProviderError()
	{
		_handler.SendStatus = HttpStatusCode.InternalServerError;
		await StartAsync();
		await Eventually(() => _assist.Current.State == AssistState.Waiting);

		var result = await Execute(new() { ["source"] = "fixed", ["text"] = "Dale" });

		Assert.That(result.ErrorCode, Is.EqualTo(ActionErrorCodes.ProviderError));
	}

	private Task StartAsync()
	{
		return _assist.StartAsync(_api, Server);
	}

	private async Task<object?> Read(string id)
	{
		return (await _assist.ReadAsync(id)).Value;
	}

	private Task<ActionResult> Execute(Dictionary<string, object> parameters)
	{
		var action = _assist.Actions.Single(a => a.Id == "reply");
		return action.CreateExecutor().ExecuteAsync(new ActionExecutionContext { Parameters = parameters });
	}

	private static async Task Eventually(Func<bool> condition)
	{
		var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
		while (!condition())
		{
			if (DateTime.UtcNow > deadline)
			{
				Assert.Fail("The condition did not hold within 5 s.");
			}

			await Task.Delay(10);
		}
	}
}
