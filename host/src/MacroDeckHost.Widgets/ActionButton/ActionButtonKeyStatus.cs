using MacroDeck.Ui.Runtime;
using MacroDeckHost.Application.Rendering;

namespace MacroDeckHost.Widgets.ActionButton;

/// <summary>
/// The live, never saved part of a key's face: the tone of each state, whether its action is running and
/// whether it can run at all. The session writes these and the view reads them.
/// </summary>
internal sealed class ActionButtonKeyStatus
{
	public ActionButtonKeyStatus(IReadOnlyDictionary<string, string>? tones = null)
	{
		Tones = new UiState<IReadOnlyDictionary<string, string>>(tones ?? WidgetStateTones.None);
	}

	public UiState<IReadOnlyDictionary<string, string>> Tones { get; }

	public UiState<bool> Running { get; } = new(false);

	public UiState<bool> Unavailable { get; } = new(false);
}
