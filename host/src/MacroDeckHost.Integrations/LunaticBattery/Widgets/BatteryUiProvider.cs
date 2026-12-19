using System.Text.Json;
using MacroDeck.Sdk.Ui;
using MacroDeck.Ui.Config;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Widgets;
using MacroDeckHost.Integrations.Ui;

namespace MacroDeckHost.Integrations.LunaticBattery.Widgets;

internal sealed class BatteryUiProvider(IBatteryWidgetSource source) : IUiProvider
{
	// The dialog "View batteries" opens.
	public const string DevicesViewId = "battery-devices";

	public IReadOnlyList<UiSurfaceDeclaration> Surfaces { get; } =
	[
		new() { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared },
		new() { Kind = UiSurfaceKinds.Preview, SessionMode = UiSessionModes.Shared },
		new() { Kind = UiSurfaceKinds.Config, SessionMode = UiSessionModes.Exclusive },
		new() { Kind = UiSurfaceKinds.Dialog, SessionMode = UiSessionModes.Exclusive }
	];

	public Task<IUiSession?> CreateSessionAsync(UiSessionRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		var surface = request.Surface;

		if (IsDevicesDialog(surface))
		{
			// Built once from what is known now: no subscription, no timer.
			return Task.FromResult<IUiSession?>(new UiViewSession(new UiView(surface, BatteryDevicesView.Build(source.Current))));
		}

		if (UiWidgetSurface.IsConfigurationFor(surface, BatteryWidgetType.QualifiedId))
		{
			return Task.FromResult<IUiSession?>(new UiViewSession(new UiView(surface,
				BatteryWidgetConfigView.Build(UiWidgetSurface.Data(surface), source.Current))));
		}

		if (!UiWidgetSurface.IsFor(surface, BatteryWidgetType.QualifiedId))
		{
			return Task.FromResult<IUiSession?>(null);
		}

		if (UiWidgetSurface.IsSampleRequested(surface))
		{
			var sample = new UiState<BatteryWidgetState>(BatteryWidgetStateResolver.Sample());
			var sampleLook = BatteryWidgetLook.Parse(UiWidgetSurface.Data(surface));
			return Task.FromResult<IUiSession?>(new UiViewSession(new UiView(surface,
				BatteryWidgetView.Build(sample, UiWidgetSafeArea.RadiusOf(surface), sampleLook))));
		}

		var data = UiWidgetSurface.Data(surface);
		var look = BatteryWidgetLook.Parse(data);
		return Task.FromResult<IUiSession?>(
			new BatteryWidgetSession(surface, source, look.FilterFor(BatteryWidgetFilter.Parse(data)), look));
	}

	private static bool IsDevicesDialog(UiSurface surface)
	{
		return surface.Kind == UiSurfaceKinds.Dialog
			&& surface.Attributes.TryGetValue(UiDialogSurfaceAttributes.ViewId, out var viewId)
			&& viewId.ValueKind == JsonValueKind.String
			&& viewId.GetString() == DevicesViewId;
	}
}
