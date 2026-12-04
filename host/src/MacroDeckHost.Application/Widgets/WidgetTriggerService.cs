using MacroDeckHost.Application.Actions;
using MacroDeckHost.Application.Deck;
using MacroDeckHost.Application.Integrations;
using MacroDeckHost.Application.Rendering;
using MacroDeckHost.Application.Secrets.Approvals;
using MacroDeckHost.Domain.Common;
using MacroDeckHost.Domain.Entities;
using MacroDeckHost.Domain.Enums;
using MacroDeckHost.Domain.Widgets;
using MacroDeckHost.Localization;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace MacroDeckHost.Application.Widgets;

/// <summary>
/// The widget-flow half of running an Action Button trigger: the implicit short-press state advance
/// followed by the bounded flow execution. Extracted from
/// <c>ExecuteActionButtonTriggerRequestMessageHandler</c> so a UI session dispatch (which never goes
/// through that transport message) and the REST/WebSocket handler share exactly one implementation of
/// this behaviour.
/// </summary>
public interface IWidgetTriggerService
{
	/// <summary>
	/// Advances the widget's active state first when <paramref name="triggerType" /> is
	/// <see cref="WidgetTriggerTypes.ShortPress" />, the button has not turned cycling off and no provider or
	/// mapping owns its state, then runs the widget's flow for that trigger - or, for a short press that the
	/// widget has no runnable flow for, its type's default action - bounded to 5 seconds. The advance never links to
	/// <paramref name="cancellationToken" /> and never escapes - a failure is logged and the flow still
	/// runs - so a press is always dispatched even if the state write threw.
	/// </summary>
	Task<ActionExecutionDispatch> ExecuteAsync(
		WidgetEntity widget,
		string triggerType,
		string? originClientId,
		Guid? originDeviceId,
		CancellationToken cancellationToken);
}

/// <summary>
/// Registered as a singleton - unlike its scoped <see cref="IActionButtonStateService" /> collaborator -
/// so a singleton UI session provider can depend on it directly, the same way
/// <see cref="WidgetIconResources" /> bridges a scoped service for its own singleton callers: a scope is
/// opened per <see cref="ExecuteAsync" /> call rather than the scoped service being captured.
/// </summary>
public sealed class WidgetTriggerService : IWidgetTriggerService
{
	// Matches the 5s bound the REST/WebSocket handler enforced before this extraction - a press must not
	// hang a client indefinitely on a stuck flow.
	private static readonly TimeSpan _pressBound = TimeSpan.FromSeconds(5);

	private readonly IServiceScopeFactory _scopeFactory;
	private readonly IActionExecutionCoordinator _coordinator;
	private readonly IWidgetDefaultShortPress _defaultShortPress;
	private readonly ILogger _logger;
	private readonly IIntegrationRegistry? _integrations;
	private readonly WidgetDerivedStateStore? _derivedStates;
	private readonly IDeckPauseState? _deckPause;

	public WidgetTriggerService(
		IServiceScopeFactory scopeFactory,
		IActionExecutionCoordinator coordinator,
		IWidgetDefaultShortPress defaultShortPress,
		ILogger logger,
		IIntegrationRegistry? integrations = null,
		WidgetDerivedStateStore? derivedStates = null,
		IDeckPauseState? deckPause = null)
	{
		_deckPause = deckPause;
		_integrations = integrations;
		_derivedStates = derivedStates;
		_scopeFactory = scopeFactory;
		_coordinator = coordinator;
		_defaultShortPress = defaultShortPress;
		_logger = logger.ForContext<WidgetTriggerService>();
	}

	public async Task<ActionExecutionDispatch> ExecuteAsync(
		WidgetEntity widget,
		string triggerType,
		string? originClientId,
		Guid? originDeviceId,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(widget);
		ArgumentException.ThrowIfNullOrWhiteSpace(triggerType);

		// The tray pause drops the press before anything happens: no state advance and no flow.
		if (_deckPause?.IsPaused == true)
		{
			_logger.Debug("Deck paused, dropped the {Trigger} press on widget {WidgetId}", triggerType, widget.Id);
			var pausedId = Guid.NewGuid();

			return new ActionExecutionDispatch(pausedId,
				new FlowExecutionResult { ExecutionId = pausedId, Status = FlowExecutionStatus.Paused });
		}

		// The phone already strips a dimmed key's events, but any other client can still send the press.
		// Refused before the state advance, so a key that cannot run never changes either.
		if (IsUnavailable(widget))
		{
			var executionId = Guid.NewGuid();

			return new ActionExecutionDispatch(executionId,
				new FlowExecutionResult
				{
					ExecutionId = executionId,
					Status = FlowExecutionStatus.Failed,
					ErrorCode = ActionExecutionErrorCodes.IntegrationDisabled,
					ErrorMessage = AppStrings.Errors.Actions.StepIntegrationDisabled()
				});
		}

		if (IsShortPress(triggerType))
		{
			// Advance before the flow runs so the flow's own vars.state and any onStateChange handler
			// observe the state this press just switched to. Never linked to the caller's token and never
			// allowed to escape: a press must still be dispatched even if the state write threw.
			try
			{
				if (CyclesStatesOnPress(widget))
				{
					using var scope = _scopeFactory.CreateScope();
					var stateService = scope.ServiceProvider.GetRequiredService<IActionButtonStateService>();

					var advance = await stateService
						.AdvanceAsync(widget.Id, StateChangeFlowDispatch.Detached, CancellationToken.None)
						.ConfigureAwait(false);

					if (!advance.Success)
					{
						_logger.Warning("Implicit state advance for widget {WidgetId} did not succeed: {Error}",
							widget.Id,
							advance.Error);
					}
				}
			}
			catch (Exception ex)
			{
				_logger.Warning(ex, "Implicit state advance for widget {WidgetId} threw", widget.Id);
			}
		}

		var flowsSource = IsShortPress(triggerType)
			? _defaultShortPress.FlowsSourceFor(widget, originDeviceId is not null) ?? widget.Data
			: widget.Data;

		return await _coordinator.RunBoundedAsync(new FlowExecutionRequest
				{
					FlowsSource = flowsSource,
					Trigger = TriggerSelector.ByType(triggerType),
					Scope = VariableScope.Widget,
					ScopeRefId = widget.Id.ToString(),
					OwnerWidgetId = widget.Id,
					Owner = FlowOwner.Widget(widget.Id),
					OriginClientId = originClientId,
					OriginDeviceId = originDeviceId
				},
				_pressBound,
				cancellationToken)
			.ConfigureAwait(false);
	}

	internal static bool IsShortPress(string triggerType)
	{
		return string.Equals(triggerType, WidgetTriggerTypes.ShortPress, StringComparison.OrdinalIgnoreCase);
	}

	private bool IsUnavailable(WidgetEntity widget)
	{
		return widget.Type == WidgetTypeIds.ActionButton
			&& WidgetAvailability.IsUnavailable(widget.Data, _derivedStates?.TryGet(widget.Id), _integrations);
	}

	private static bool CyclesStatesOnPress(WidgetEntity widget)
	{
		if (widget.Type != WidgetTypeIds.ActionButton)
		{
			return false;
		}

		var data = ActionButtonStateJson.Normalize(ActionButtonStateJson.ParseDataBag(widget.Data));
		return ActionButtonStateModel.Read(data).AdvancesOnPress;
	}
}
