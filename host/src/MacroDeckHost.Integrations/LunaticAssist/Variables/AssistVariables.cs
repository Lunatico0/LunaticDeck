using MacroDeck.Sdk.Variables;
using MacroDeckHost.Integrations.LunaticAssist.Models;
using Strings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticAssist.Variables;

namespace MacroDeckHost.Integrations.LunaticAssist.Variables;

// The three variables, read straight from the last deck the server sent.
internal static class AssistVariables
{
	public const string StateName = "lunatic_assist_state";
	public const string UnansweredName = "lunatic_assist_unanswered";
	public const string LastSummaryName = "lunatic_assist_last_summary";

	public static readonly string StateId = Id(StateName);
	public static readonly string UnansweredId = Id(UnansweredName);
	public static readonly string LastSummaryId = Id(LastSummaryName);

	public static readonly IReadOnlyList<string> AllIds = [StateId, UnansweredId, LastSummaryId];

	// The server pushes every change, so the host's own refresh is only a safety net.
	private static readonly TimeSpan HostRefreshInterval = TimeSpan.FromSeconds(30);

	public static IReadOnlyList<VariableDefinition> Definitions()
	{
		return
		[
			VariableDefinition.Eager(StateName, VariableType.Text, refreshInterval: HostRefreshInterval) with
			{
				DisplayName = Strings.State(),
				Description = Strings.StateDescription()
			},
			VariableDefinition.Eager(UnansweredName, VariableType.Numeric, 0, HostRefreshInterval) with
			{
				DisplayName = Strings.Unanswered(),
				Description = Strings.UnansweredDescription()
			},
			VariableDefinition.Eager(LastSummaryName, VariableType.Text, refreshInterval: HostRefreshInterval) with
			{
				DisplayName = Strings.LastSummary(),
				Description = Strings.LastSummaryDescription()
			}
		];
	}

	public static VariableReading Read(AssistDeck deck, string localId)
	{
		if (localId == StateId)
		{
			return VariableReading.Of(StateValue(deck.State));
		}

		if (localId == UnansweredId)
		{
			return VariableReading.Of(deck.Unanswered);
		}

		if (localId == LastSummaryId)
		{
			return VariableReading.Of(deck.Last?.Summary ?? string.Empty);
		}

		return VariableReading.Unavailable;
	}

	// The ids whose value differs between two decks.
	public static IReadOnlyList<string> Changed(AssistDeck before, AssistDeck after)
	{
		return [.. AllIds.Where(id => !Equals(Read(before, id).Value, Read(after, id).Value))];
	}

	public static string StateValue(AssistState state)
	{
		return state switch
		{
			AssistState.Waiting => "waiting",
			AssistState.Thinking => "thinking",
			AssistState.Idle => "idle",
			AssistState.Error => "error",
			_ => "off"
		};
	}

	private static string Id(string name)
	{
		return name.Replace('_', '-');
	}
}
