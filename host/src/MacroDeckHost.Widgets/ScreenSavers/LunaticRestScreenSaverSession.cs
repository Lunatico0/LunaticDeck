using System.Globalization;
using MacroDeck.Sdk.Batteries;
using MacroDeck.Sdk.Ui;
using MacroDeck.Ui.Model.Events;
using MacroDeck.Ui.Model.Nodes;
using MacroDeck.Ui.Model.Patches;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using MacroDeckHost.Application.Variables;
using MacroDeckHost.Domain.Enums;
using MacroDeckHost.Widgets.Battery;

namespace MacroDeckHost.Widgets.ScreenSavers;

internal sealed class LunaticRestScreenSaverSession : IUiSession
{
	/// <summary>The Assist variable that counts the messages still waiting for an answer.</summary>
	public const string UnansweredVariable = "lunatic_assist_unanswered";

	private static readonly BatteryWidgetData _batteryDefaults = new();

	private readonly UiView _view;
	private readonly UiState<LunaticRestViewState> _state;
	private readonly IBatteryApi _batteries;
	private readonly VariableRegistry _variables;
	private readonly IVariableChangeNotifier _variableChanges;

	// Both signals arrive on other threads while a client drains this view; resolving under the lock keeps
	// two changes from landing out of order and a late one from writing into a disposed view.
	private readonly Lock _sync = new();
	private bool _disposed;

	public LunaticRestScreenSaverSession(
		ClockScreenSaverData config,
		UiSurface surface,
		IBatteryApi batteries,
		VariableRegistry variables,
		IVariableChangeNotifier variableChanges)
	{
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(batteries);
		ArgumentNullException.ThrowIfNull(variables);
		ArgumentNullException.ThrowIfNull(variableChanges);

		_batteries = batteries;
		_variables = variables;
		_variableChanges = variableChanges;
		_state = new UiState<LunaticRestViewState>(Resolve());
		_view = new UiView(surface, LunaticRestScreenSaverView.Build(config, _state));

		_view.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
		_view.HandlerFaulted += (_, fault)
			=> Faulted?.Invoke(this, new UiSessionFaultedEventArgs(fault.Exception.Message, fault.Exception));

		_batteries.Changed += OnBatteriesChanged;
		_variableChanges.Changed += OnVariableChanged;
	}

	public event EventHandler? Changed;

	public event EventHandler<UiSessionFaultedEventArgs>? Faulted;

	public UiTree BuildTree()
	{
		lock (_sync)
		{
			return _view.Tree;
		}
	}

	public IReadOnlyList<UiPatch> DrainPatches()
	{
		lock (_sync)
		{
			return _view.DrainPatches();
		}
	}

	public void Dispatch(UiEvent uiEvent)
	{
		_view.Dispatch(uiEvent);
	}

	public ValueTask DisposeAsync()
	{
		_batteries.Changed -= OnBatteriesChanged;
		_variableChanges.Changed -= OnVariableChanged;

		lock (_sync)
		{
			_disposed = true;
		}

		return ValueTask.CompletedTask;
	}

	private void OnBatteriesChanged(object? sender, BatteryDevicesChangedEventArgs args)
	{
		Refresh();
	}

	private void OnVariableChanged(object? sender, VariableChangedEventArgs args)
	{
		if (string.Equals(args.Name, UnansweredVariable, StringComparison.Ordinal))
		{
			Refresh();
		}
	}

	private void Refresh()
	{
		lock (_sync)
		{
			if (!_disposed)
			{
				_state.Set(Resolve());
			}
		}
	}

	private LunaticRestViewState Resolve()
	{
		return new LunaticRestViewState
		{
			Unanswered = Unanswered(),
			Faces =
			[
				.. _batteries.Devices.Take(BatteryWidgetData.MaxDevices)
					.Select(device => BatteryViewStateResolver.Face(device, _batteryDefaults))
			]
		};
	}

	private int Unanswered()
	{
		var variable = _variables.FindByName(VariableScope.Global, null, UnansweredVariable);

		return variable is not null
			&& double.TryParse(variable.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var count)
			&& double.IsFinite(count)
			&& count >= 1
				? (int)Math.Min(count, int.MaxValue)
				: 0;
	}
}
