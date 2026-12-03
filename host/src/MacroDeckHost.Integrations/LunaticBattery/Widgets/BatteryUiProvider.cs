using MacroDeck.Sdk.Ui;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Widgets;
using MacroDeckHost.Integrations.Ui;

namespace MacroDeckHost.Integrations.LunaticBattery.Widgets;

internal sealed class BatteryUiProvider(IBatteryWidgetSource source) : IUiProvider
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
		if (!UiWidgetSurface.IsFor(surface, BatteryWidgetType.QualifiedId))
		{
			return Task.FromResult<IUiSession?>(null);
		}

		if (UiWidgetSurface.IsSampleRequested(surface))
		{
			var sample = new UiState<BatteryWidgetState>(BatteryWidgetStateResolver.Sample());
			return Task.FromResult<IUiSession?>(new UiViewSession(new UiView(surface,
				BatteryWidgetView.Build(sample, UiWidgetSafeArea.RadiusOf(surface)))));
		}

		return Task.FromResult<IUiSession?>(new BatteryWidgetSession(surface, source));
	}
}
