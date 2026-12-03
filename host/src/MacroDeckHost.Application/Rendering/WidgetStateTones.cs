using MacroDeck.Sdk.Actions;

namespace MacroDeckHost.Application.Rendering;

/// <summary>
/// Reads each state's tone live from the provider's own state definitions. A tone is never stored,
/// so a provider that changes it is followed on the next resolution with no migration.
/// </summary>
public static class WidgetStateTones
{
	public static readonly IReadOnlyDictionary<string, string> None
		= new Dictionary<string, string>(StringComparer.Ordinal);

	/// <summary>
	/// Maps state id to tone, keeping only "active" and "danger" (exact match). Neutral, unknown and
	/// missing tones are left out, so a reader draws them as it does today.
	/// </summary>
	public static IReadOnlyDictionary<string, string> From(IEnumerable<ActionStateDefinition> states)
	{
		ArgumentNullException.ThrowIfNull(states);

		Dictionary<string, string>? tones = null;

		foreach (var state in states)
		{
			if (state.DefaultAppearance?.Tone is ActionStateTones.Active or ActionStateTones.Danger)
			{
				tones ??= new Dictionary<string, string>(StringComparer.Ordinal);
				tones[state.Id] = state.DefaultAppearance.Tone;
			}
		}

		return tones ?? None;
	}
}
