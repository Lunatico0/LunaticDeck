using MacroDeckHost.Application.Actions;
using MacroDeckHost.Application.Deck;
using MacroDeckHost.Application.HostLocking;
using MacroDeckHost.Application.Scripts;
using MacroDeckHost.Application.Services;
using MacroDeckHost.Application.Ui.Sessions;
using MacroDeckHost.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;
using ILogger = Serilog.ILogger;

namespace MacroDeckHost.Widgets.ActionButton;

/// <summary>
/// Runs a Display's script on its interval while the containing UI session is on screen on a client that is not
/// resting, and hands each run's Script-scope <c>output</c> variable to <c>onOutput</c>.
///
/// <para>
/// One timer per started loop, none while stopped. A tick is skipped while the previous run is still going, a run
/// is cancelled once it exceeds the interval, and a result that arrives after a stop or a restart is dropped. The
/// end of a screensaver of the session's clients runs the script at once, under the same no-overlap rule, and so
/// does an attach that makes a hidden session visible.
/// </para>
/// </summary>
internal sealed class ActionButtonScriptLoop : IAsyncDisposable
{
	private const string OutputVariable = "output";

	// One gate per script, shared by every Display that shows it: two loops never run the same script and read
	// its output at the same time. A gate lives only while a run holds it or waits on it. It serializes only
	// these Display loops: a run of the same script from a flow or from the phone does not take it.
	private static readonly Dictionary<Guid, ScriptGate> _scriptGates = [];
	private static readonly Lock _scriptGatesLock = new();

	private readonly IServiceScopeFactory _scopes;
	private readonly TimeProvider _time;
	private readonly IUiSessionVisibility _visibility;
	private readonly Action<string?> _onOutput;
	private readonly ILogger? _logger;
	private readonly string? _ownerWidgetId;
	private readonly IDeckPauseState? _deckPause;
	private readonly IHostLockState? _hostLock;
	private readonly Lock _gate = new();

	private string? _sessionId;
	private Guid _scriptId;
	private TimeSpan _interval;
	private ITimer? _timer;
	private IDisposable? _restEnded;
	private IDisposable? _attached;
	private CancellationTokenSource? _run;
	private Task? _task;
	private long _generation;
	private bool _running;
	private bool _pending;
	private bool _failureLogged;
	private bool _wasVisible;
	private bool _disposed;

	public ActionButtonScriptLoop(
		IServiceScopeFactory scopes,
		TimeProvider time,
		IUiSessionVisibility visibility,
		Action<string?> onOutput,
		ILogger? logger,
		string? ownerWidgetId = null)
	{
		ArgumentNullException.ThrowIfNull(scopes);
		ArgumentNullException.ThrowIfNull(time);
		ArgumentNullException.ThrowIfNull(visibility);
		ArgumentNullException.ThrowIfNull(onOutput);

		_scopes = scopes;
		_time = time;
		_visibility = visibility;
		_onOutput = onOutput;
		_logger = logger;
		_ownerWidgetId = ownerWidgetId;

		// Both are singletons: resolved once here, so a held tick is skipped without a scope or a thread.
		using var scope = scopes.CreateScope();
		_deckPause = scope.ServiceProvider.GetService<IDeckPauseState>();
		_hostLock = scope.ServiceProvider.GetService<IHostLockState>();
	}

	/// <summary>Starts, or restarts on a new script or interval. Returns false when it was already running with
	/// the same arguments, so nothing changed.</summary>
	public bool Start(string hostSessionId, Guid scriptId, TimeSpan interval)
	{
		ArgumentException.ThrowIfNullOrEmpty(hostSessionId);

		CancellationTokenSource? cancel;

		lock (_gate)
		{
			if (_disposed)
			{
				return false;
			}

			if (_timer is not null
			    && string.Equals(_sessionId, hostSessionId, StringComparison.Ordinal)
			    && _scriptId == scriptId
			    && _interval == interval)
			{
				return false;
			}

			cancel = StopLocked();

			_sessionId = hostSessionId;
			_scriptId = scriptId;
			_interval = interval;
			_failureLogged = false;
			_wasVisible = false;

			// A run of the old script still going: the new one starts as soon as it ends.
			_pending = _running;
			_restEnded = _visibility.SubscribeRestEnded(hostSessionId, TryRun);
			_attached = _visibility.SubscribeAttached(hostSessionId, OnAttached);
			_timer = _time.CreateTimer(_ => TryRun(), null, TimeSpan.Zero, interval);
		}

		Cancel(cancel);

		return true;
	}

	public void Stop()
	{
		CancellationTokenSource? cancel;

		lock (_gate)
		{
			cancel = StopLocked();
		}

		Cancel(cancel);
	}

	public async ValueTask DisposeAsync()
	{
		Task? task;
		CancellationTokenSource? cancel;

		lock (_gate)
		{
			if (_disposed)
			{
				return;
			}

			cancel = StopLocked();
			_disposed = true;
			task = _task;
		}

		Cancel(cancel);

		if (task is not null)
		{
			try
			{
				await task.ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
			}
		}
	}

	/// <summary>Drops the timer and the rest subscription and returns the run to cancel, which the caller cancels
	/// once it left the gate: a cancelled run may finish inline and take the gate itself.</summary>
	private CancellationTokenSource? StopLocked()
	{
		_generation++;
		_pending = false;
		_timer?.Dispose();
		_timer = null;
		_restEnded?.Dispose();
		_restEnded = null;
		_attached?.Dispose();
		_attached = null;

		return _run;
	}

	private static void Cancel(CancellationTokenSource? run)
	{
		try
		{
			run?.Cancel();
		}
		catch (ObjectDisposedException)
		{
			// The run ended and released its source in the meantime.
		}
	}

	private void TryRun()
	{
		TryRun(false);
	}

	/// <summary>An attach runs the script at once only when it turns a hidden session visible: a second client
	/// joining a session already on screen waits for the next tick.</summary>
	private void OnAttached()
	{
		TryRun(true);
	}

	private void TryRun(bool onlyIfHidden)
	{
		lock (_gate)
		{
			if (_disposed || _timer is null || _sessionId is null)
			{
				return;
			}

			if (_running || (onlyIfHidden && _wasVisible))
			{
				return;
			}

			_wasVisible = _visibility.IsVisible(_sessionId);

			if (!_wasVisible)
			{
				return;
			}

			if (IsHeld())
			{
				// Paused deck or locked PC: the tick is skipped and the last value stays.
				return;
			}

			_running = true;
			_pending = false;
			var generation = _generation;
			var scriptId = _scriptId;
			var interval = _interval;
			// No timeout yet: it starts once the script gate is taken, so waiting on another Display's run of
			// the same script never eats into this run's time.
			var run = new CancellationTokenSource(Timeout.InfiniteTimeSpan, _time);
			_run = run;
			_task = Task.Run(() => RunAsync(generation, scriptId, interval, run), CancellationToken.None);
		}
	}

	private async Task RunAsync(long generation, Guid scriptId, TimeSpan interval, CancellationTokenSource run)
	{
		try
		{
			string? output;

			await using (var scope = _scopes.CreateAsyncScope())
			{
				var gate = AcquireGate(scriptId);

				try
				{
					await gate.Semaphore.WaitAsync(run.Token).ConfigureAwait(false);

					try
					{
						run.CancelAfter(interval);
						var runner = scope.ServiceProvider.GetRequiredService<IScriptRunner>();
						var result = await runner.RunAsync(scriptId, null, run.Token, ownerWidgetId: _ownerWidgetId)
							.ConfigureAwait(false);

						if (result.Status is FlowExecutionStatus.Paused)
						{
							// The deck was paused while the run started: the last value stays.
							return;
						}

						if (result.Status is FlowExecutionStatus.Failed or FlowExecutionStatus.Cancelled)
						{
							if (run.IsCancellationRequested)
							{
								// Timed out or stopped: the last value stays.
								return;
							}

							LogFailureOnce(generation, scriptId, result.ErrorCode, null);
							Deliver(generation, null, false);

							return;
						}

						var variables = scope.ServiceProvider.GetRequiredService<IVariableService>();
						var entries = await variables.GetByScope(VariableScope.Script, scriptId.ToString())
							.ConfigureAwait(false);

						output = entries
							.FirstOrDefault(v => string.Equals(v.Name, OutputVariable, StringComparison.Ordinal))
							?.Value;
					}
					finally
					{
						gate.Semaphore.Release();
					}
				}
				finally
				{
					ReleaseGate(scriptId, gate);
				}
			}

			Deliver(generation, output, true);
		}
		catch (OperationCanceledException) when (run.IsCancellationRequested)
		{
			// Timed out or stopped: the last value stays.
		}
		catch (Exception exception)
		{
			LogFailureOnce(generation, scriptId, null, exception);
			Deliver(generation, null, false);
		}
		finally
		{
			bool again;

			lock (_gate)
			{
				_running = false;

				if (ReferenceEquals(_run, run))
				{
					_run = null;
				}

				again = _pending && _timer is not null && !_disposed;
			}

			run.Dispose();

			if (again)
			{
				TryRun();
			}
		}
	}

	/// <summary>How many scripts hold a run gate right now. Zero once no loop is running or waiting.</summary>
	internal static int ScriptGateCount
	{
		get
		{
			lock (_scriptGatesLock)
			{
				return _scriptGates.Count;
			}
		}
	}

	private bool IsHeld()
	{
		return _deckPause?.IsPaused == true || _hostLock?.IsLocked == true;
	}

	private static ScriptGate AcquireGate(Guid scriptId)
	{
		lock (_scriptGatesLock)
		{
			if (!_scriptGates.TryGetValue(scriptId, out var gate))
			{
				gate = new ScriptGate();
				_scriptGates[scriptId] = gate;
			}

			gate.Users++;

			return gate;
		}
	}

	/// <summary>Drops the gate once no run holds it or waits on it, so a script nobody shows leaves nothing
	/// behind.</summary>
	private static void ReleaseGate(Guid scriptId, ScriptGate gate)
	{
		lock (_scriptGatesLock)
		{
			gate.Users--;

			if (gate.Users == 0)
			{
				_scriptGates.Remove(scriptId);
				gate.Semaphore.Dispose();
			}
		}
	}

	private void Deliver(long generation, string? output, bool succeeded)
	{
		lock (_gate)
		{
			if (_disposed || generation != _generation)
			{
				return;
			}

			if (succeeded)
			{
				_failureLogged = false;
			}

			_onOutput(output);
		}
	}

	private void LogFailureOnce(long generation, Guid scriptId, string? errorCode, Exception? exception)
	{
		lock (_gate)
		{
			if (_disposed || generation != _generation || _failureLogged)
			{
				return;
			}

			_failureLogged = true;
		}

		_logger?.Warning(exception,
			"Display script {ScriptId} failed ({ErrorCode}); the Display shows its empty text until it succeeds",
			scriptId,
			errorCode ?? exception?.GetType().Name);
	}

	private sealed class ScriptGate
	{
		public SemaphoreSlim Semaphore { get; } = new(1, 1);

		public int Users { get; set; }
	}
}
