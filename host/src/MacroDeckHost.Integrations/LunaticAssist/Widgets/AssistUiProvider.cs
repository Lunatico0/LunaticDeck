using MacroDeck.Sdk.Ui;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Resources;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Widgets;
using MacroDeckHost.Integrations.Ui;

namespace MacroDeckHost.Integrations.LunaticAssist.Widgets;

internal sealed class AssistUiProvider(IAssistDeckSource source, Func<IUiResourceRegistry?>? resources = null) : IUiProvider
{
	public IReadOnlyList<UiSurfaceDeclaration> Surfaces { get; } =
	[
		new() { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared },
		new() { Kind = UiSurfaceKinds.Preview, SessionMode = UiSessionModes.Shared },
		new() { Kind = UiSurfaceKinds.Config, SessionMode = UiSessionModes.Exclusive }
	];

	public async Task<IUiSession?> CreateSessionAsync(UiSessionRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		var surface = request.Surface;
		if (UiWidgetSurface.IsConfigurationFor(surface, AssistWidgetType.QualifiedId))
		{
			return new UiViewSession(new UiView(surface, AssistWidgetConfigView.Build(UiWidgetSurface.Data(surface))));
		}

		if (!UiWidgetSurface.IsFor(surface, AssistWidgetType.QualifiedId))
		{
			return null;
		}

		var icon = new UiState<UiResource?>(
			await AssistWidgetIcons.ResolveAsync(resources?.Invoke(), cancellationToken).ConfigureAwait(false));

		var look = AssistWidgetLook.Parse(UiWidgetSurface.Data(surface));

		if (UiWidgetSurface.IsSampleRequested(surface))
		{
			var sample = new UiState<AssistWidgetState>(AssistWidgetStateResolver.Sample());
			return new UiViewSession(new UiView(surface,
				AssistWidgetView.Build(sample,
					_ => UiEventOutcome.Rejected("The preview does not send replies."),
					UiWidgetSafeArea.RadiusOf(surface),
					icon,
					look)));
		}

		return new AssistWidgetSession(surface, source, TimeZoneInfo.Local, icon, look);
	}
}
