using MacroDeck.Localization;
using MacroDeck.Sdk.Actions;
using MacroDeckHost.Integrations.LunaticAssist.Models;
using ActionStrings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticAssist.Actions.Reply;
using Errors = MacroDeckHost.Localization.AppStrings.Integrations.LunaticAssist.Errors;
using Params = MacroDeckHost.Localization.AppStrings.Integrations.LunaticAssist.Params;

namespace MacroDeckHost.Integrations.LunaticAssist.Actions;

internal enum AssistSendOutcome
{
	Sent,
	Refused,
	Unreachable
}

internal interface IAssistReplyTarget
{
	AssistDeck Current { get; }

	Task<AssistSendOutcome> SendAsync(string conversationId, string text, CancellationToken cancellationToken);
}

// "Reply to Lunatic Assist": sends a fixed text, or the first suggestion of the last message, to the last
// conversation the server reported.
internal sealed class AssistReplyAction(IAssistReplyTarget target) : IActionDefinition
{
	public const string ActionId = "reply";
	public const string SourceParameter = "source";
	public const string TextParameter = "text";
	public const string FixedSource = "fixed";
	public const string FirstSuggestionSource = "first-suggestion";

	public string Id => ActionId;

	public LocalizedText Name => ActionStrings.Name();

	public LocalizedText Description => ActionStrings.Description();

	public IReadOnlyList<ActionParameter> Parameters { get; } =
	[
		ActionParameter.Choice(SourceParameter,
			[
				new ActionParameterOption { Value = FixedSource, Label = Params.FixedText() },
				new ActionParameterOption { Value = FirstSuggestionSource, Label = Params.FirstSuggestion() }
			],
			Params.Source(),
			defaultValue: FixedSource,
			required: true),
		ActionParameter.Text(TextParameter, Params.Text(), maxLength: 2000).OnlyWhen(SourceParameter, FixedSource)
	];

	public IActionExecutor CreateExecutor()
	{
		return new Executor(target);
	}

	private sealed class Executor(IAssistReplyTarget target) : IActionExecutor
	{
		public async Task<ActionResult> ExecuteAsync(ActionExecutionContext context)
		{
			var deck = target.Current;
			var source = context.Parameters.GetValueOrDefault(SourceParameter) as string ?? FixedSource;

			string text;
			if (source == FirstSuggestionSource)
			{
				if (deck.State == AssistState.Off)
				{
					return NotConnected();
				}

				if (deck.Last?.Suggestions is not [var first, ..])
				{
					return ActionResult.Failed(ActionErrorCodes.Unavailable, Errors.NoSuggestion());
				}

				text = first;
			}
			else
			{
				if (context.Parameters.GetValueOrDefault(TextParameter) is not string raw ||
					string.IsNullOrWhiteSpace(raw))
				{
					return ActionResult.Failed(ActionErrorCodes.InvalidParameter, Errors.EnterText());
				}

				text = raw.Trim();
			}

			if (deck.State == AssistState.Off)
			{
				return NotConnected();
			}

			if (deck.Last?.ConversationId is not { Length: > 0 } conversationId)
			{
				return ActionResult.Failed(ActionErrorCodes.Unavailable, Errors.NoConversation());
			}

			return await target.SendAsync(conversationId, text, context.CancellationToken).ConfigureAwait(false) switch
			{
				AssistSendOutcome.Sent => ActionResult.Success(),
				AssistSendOutcome.Refused => ActionResult.Failed(ActionErrorCodes.ProviderError, Errors.SendFailed()),
				_ => NotConnected()
			};
		}

		private static ActionResult NotConnected()
		{
			return ActionResult.Failed(ActionErrorCodes.NotConnected, Errors.NotConnected());
		}
	}
}
