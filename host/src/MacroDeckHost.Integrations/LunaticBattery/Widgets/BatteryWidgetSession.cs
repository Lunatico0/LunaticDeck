using MacroDeck.Sdk.Ui;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Events;
using MacroDeck.Ui.Model.Nodes;
using MacroDeck.Ui.Model.Patches;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Widgets;

namespace MacroDeckHost.Integrations.LunaticBattery.Widgets;

// One widget on one deck: redraws when the integration publishes a new snapshot, showing the devices the
// user chose. It claims no press, so a tap runs the user's flow or the default action.
internal sealed class BatteryWidgetSession : IUiSession
{
	private readonly IBatteryWidgetSource _source;
	private readonly BatteryWidgetFilter _filter;
	private readonly UiState<BatteryWidgetState> _state;
	private readonly UiView _view;
	private readonly Lock _sync = new();

	private bool _disposed;

	public BatteryWidgetSession(UiSurface surface, IBatteryWidgetSource source, BatteryWidgetFilter? filter = null, BatteryWidgetLook? look = null)
	{
		ArgumentNullException.ThrowIfNull(surface);
		ArgumentNullException.ThrowIfNull(source);

		_source = source;
		_filter = filter ?? BatteryWidgetFilter.None;
		_state = new UiState<BatteryWidgetState>(BatteryWidgetStateResolver.Resolve(source.Current, _filter));
		_view = new UiView(surface, BatteryWidgetView.Build(_state, UiWidgetSafeArea.RadiusOf(surface), look));
		_view.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
		_view.HandlerFaulted += (_, fault)
			=> Faulted?.Invoke(this, new UiSessionFaultedEventArgs(fault.Exception.Message, fault.Exception));
		_source.Changed += OnChanged;
	}

	public event EventHandler? Changed;

	public event EventHandler<UiSessionFaultedEventArgs>? Faulted;

	public UiTree BuildTree()
	{
		return _view.Tree;
	}

	public IReadOnlyList<UiPatch> DrainPatches()
	{
		return _view.DrainPatches();
	}

	public void Dispatch(UiEvent uiEvent)
	{
		_view.Dispatch(uiEvent);
	}

	public void Dispatch(UiEvent uiEvent, IUiEventOrigin origin)
	{
		_view.Dispatch(uiEvent);
	}

	public ValueTask DisposeAsync()
	{
		_source.Changed -= OnChanged;

		lock (_sync)
		{
			_disposed = true;
		}

		_view.Dispose();
		return ValueTask.CompletedTask;
	}

	private void OnChanged(object? sender, EventArgs args)
	{
		lock (_sync)
		{
			if (_disposed)
			{
				return;
			}

			var next = BatteryWidgetStateResolver.Resolve(_source.Current, _filter);
			if (next != _state.Value)
			{
				using (_view.Batch())
				{
					_state.Set(next);
				}
			}
		}
	}
}
