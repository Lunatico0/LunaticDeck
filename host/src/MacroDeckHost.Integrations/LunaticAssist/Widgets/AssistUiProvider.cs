using MacroDeck.Sdk.Ui;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Widgets;
using MacroDeckHost.Integrations.Ui;

namespace MacroDeckHost.Integrations.LunaticAssist.Widgets;

internal sealed class AssistUiProvider(IAssistDeckSource source) : IUiProvider
{
	public IReadOnlyList<UiSurfaceDeclaration> Surfaces { get; } =
	[
		new() { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared },
		new() { Kind = UiSurfaceKinds.Preview, SessionMode = UiSessionModes.Shared }
	];

	public Task<IUiSession?> CreateSessionAsync(UiSessionRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		var surface = request.Surface;
		if (!UiWidgetSurface.IsFor(surface, AssistWidgetType.QualifiedId))
		{
			return Task.FromResult<IUiSession?>(null);
		}

		if (UiWidgetSurface.IsSampleRequested(surface))
		{
			var sample = new UiState<AssistWidgetState>(AssistWidgetStateResolver.Sample());
			return Task.FromResult<IUiSession?>(new UiViewSession(new UiView(surface,
				AssistWidgetView.Build(sample,
					_ => UiEventOutcome.Rejected("The preview does not send replies."),
					UiWidgetSafeArea.RadiusOf(surface)))));
		}

		return Task.FromResult<IUiSession?>(new AssistWidgetSession(surface, source, TimeZoneInfo.Local));
	}
}
