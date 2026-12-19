using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.Ui;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Events;
using MacroDeck.Ui.Model.Nodes;
using MacroDeck.Ui.Model.Patches;
using MacroDeck.Ui.Model.Resources;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Widgets;
using MacroDeckHost.Integrations.LunaticAssist.Actions;

namespace MacroDeckHost.Integrations.LunaticAssist.Widgets;

// One widget on one deck: redraws when the integration publishes a new deck, and sends a pressed quick reply
// through the "Reply to Lunatic Assist" action, so the widget and the action fail the same way.
internal sealed class AssistWidgetSession : IUiSession
{
	private readonly IAssistDeckSource _source;
	private readonly TimeZoneInfo _zone;
	private readonly UiState<AssistWidgetState> _state;
	private readonly UiView _view;
	private readonly Lock _sync = new();
	private readonly Lock _dispatch = new();

	private IUiEventOrigin? _origin;
	private bool _disposed;

	public AssistWidgetSession(
		UiSurface surface,
		IAssistDeckSource source,
		TimeZoneInfo zone,
		UiState<UiResource?>? icon = null,
		AssistWidgetLook? look = null)
	{
		ArgumentNullException.ThrowIfNull(surface);
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(zone);

		_source = source;
		_zone = zone;
		_state = new UiState<AssistWidgetState>(AssistWidgetStateResolver.Resolve(source.Current, zone));
		_view = new UiView(surface, AssistWidgetView.Build(_state, Press, UiWidgetSafeArea.RadiusOf(surface), icon, look));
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
		Deliver(uiEvent, null);
	}

	public void Dispatch(UiEvent uiEvent, IUiEventOrigin origin)
	{
		Deliver(uiEvent, origin);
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

	internal UiEventOutcome Press(string text)
	{
		if (_state.Value.IsOff)
		{
			return UiEventOutcome.Rejected("Lunatic Assist is not connected.");
		}

		_ = SendAsync(text, _origin);
		return UiEventOutcome.Accepted;
	}

	private async Task SendAsync(string text, IUiEventOrigin? origin)
	{
		var result = await new AssistReplyAction(_source).CreateExecutor()
			.ExecuteAsync(new ActionExecutionContext
			{
				Parameters = new Dictionary<string, object>
				{
					[AssistReplyAction.SourceParameter] = AssistReplyAction.FixedSource,
					[AssistReplyAction.TextParameter] = text
				}
			})
			.ConfigureAwait(false);

		if (result.Status != ActionResultStatus.Succeeded && origin is not null)
		{
			await origin.ReportFailureAsync(result.ErrorMessage).ConfigureAwait(false);
		}
	}

	private void Deliver(UiEvent uiEvent, IUiEventOrigin? origin)
	{
		lock (_dispatch)
		{
			_origin = origin;
			try
			{
				_view.Dispatch(uiEvent);
			}
			finally
			{
				_origin = null;
			}
		}
	}

	private void OnChanged(object? sender, EventArgs args)
	{
		lock (_sync)
		{
			if (_disposed)
			{
				return;
			}

			var next = AssistWidgetStateResolver.Resolve(_source.Current, _zone);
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
