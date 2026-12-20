using System.Globalization;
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
using MacroDeckHost.Integrations.LunaticAssist.Models;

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

	// Which message is visible (0 is the newest) and the key of the newest one, to tell a new message from a redraw.
	// Taken alone and never held while the view runs, so a swipe inside a dispatch cannot wait on a redraw.
	private readonly Lock _position = new();

	private IUiEventOrigin? _origin;
	private bool _disposed;
	private int _index;
	private string? _newest;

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
		_newest = NewestKey(source.Current);
		_state = new UiState<AssistWidgetState>(AssistWidgetStateResolver.Resolve(source.Current, zone));
		_view = new UiView(surface,
			AssistWidgetView.Build(_state, Press, UiWidgetSafeArea.RadiusOf(surface), icon, look, Move));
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

		_ = SendAsync(text, _state.Value.ConversationId, _origin);
		return UiEventOutcome.Accepted;
	}

	// A swipe: left shows the next older message, right the previous one, and it stops at both ends.
	internal UiEventOutcome Move(int step)
	{
		int index;
		lock (_position)
		{
			var last = Math.Max(0, _source.Current.Messages.Count - 1);
			index = Math.Clamp(_index + step, 0, last);
			if (index == _index)
			{
				return UiEventOutcome.Accepted;
			}

			_index = index;
		}

		_state.Set(AssistWidgetStateResolver.Resolve(_source.Current, _zone, index));
		return UiEventOutcome.Accepted;
	}

	private static string? NewestKey(AssistDeck deck)
	{
		return deck.Messages is [var newest, ..]
			? newest.Timestamp?.UtcTicks.ToString(CultureInfo.InvariantCulture) + "|" + newest.ConversationId
			: null;
	}

	private async Task SendAsync(string text, string? conversationId, IUiEventOrigin? origin)
	{
		var result = await new AssistReplyAction(new VisibleMessageTarget(_source, conversationId)).CreateExecutor()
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

			int index;
			lock (_position)
			{
				var deck = _source.Current;
				var key = NewestKey(deck);
				if (key != _newest)
				{
					_newest = key;
					_index = 0;
				}

				_index = Math.Clamp(_index, 0, Math.Max(0, deck.Messages.Count - 1));
				index = _index;
			}

			var next = AssistWidgetStateResolver.Resolve(_source.Current, _zone, index);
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

// The reply action sends to the conversation of "Last". A quick reply of the widget answers the message it was
// drawn for, so this shows the action a deck whose last message is that conversation.
internal sealed class VisibleMessageTarget(IAssistDeckSource source, string? conversationId) : IAssistReplyTarget
{
	public AssistDeck Current
	{
		get
		{
			var deck = source.Current;
			return deck with { Last = (deck.Last ?? new AssistLast(null, null, null, [], null)) with { ConversationId = conversationId } };
		}
	}

	public Task<AssistSendOutcome> SendAsync(string id, string text, CancellationToken cancellationToken)
	{
		return source.SendAsync(id, text, cancellationToken);
	}
}
