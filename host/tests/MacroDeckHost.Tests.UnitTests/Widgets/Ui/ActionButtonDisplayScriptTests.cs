using System.Collections.Concurrent;
using System.Text.Json;
using MacroDeckHost.Application.Actions;
using MacroDeckHost.Application.Deck;
using MacroDeckHost.Application.HostLocking;
using MacroDeckHost.Application.Rendering;
using MacroDeckHost.Application.Scripts;
using MacroDeckHost.Application.Services;
using MacroDeckHost.Application.Ui.Resources;
using MacroDeckHost.Application.Ui.Sessions;
using MacroDeckHost.Application.Ui.Transport.Messages.Widgets;
using MacroDeckHost.Application.Variables;
using MacroDeckHost.Domain.Common;
using MacroDeckHost.Domain.Entities;
using MacroDeckHost.Domain.Enums;
using MacroDeckHost.Tests.UnitTests.Delegation;
using MacroDeckHost.Tests.UnitTests.TestSupport;
using MacroDeckHost.Widgets.ActionButton;
using MacroDeck.Sdk.Identity;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace MacroDeckHost.Tests.UnitTests.Widgets.Ui;

[TestFixture]
public class ActionButtonDisplayScriptTests
{
	private const string HostSessionId = "0193b0c0aa0b7c3e8d1f2a3b4c5d6e7f";
	private const string WidgetId = "33333333-3333-3333-3333-333333333333";

	private static readonly Guid _scriptA = Guid.Parse("11111111-1111-1111-1111-111111111111");
	private static readonly Guid _scriptB = Guid.Parse("22222222-2222-2222-2222-222222222222");

	private ActionButtonDisplayState _display = null!;
	private FakeTimeProvider _time = null!;
	private FakeVisibility _visibility = null!;
	private FakeScriptRunner _runner = null!;
	private FakeScriptVariables _variables = null!;
	private CountingSink _log = null!;
	private ServiceProvider _services = null!;
	private ActionButtonWidgetData _config = null!;
	private DeckPauseState _pause = null!;
	private FakeHostLockState _hostLock = null!;

	[SetUp]
	public void SetUp()
	{
		_display = new ActionButtonDisplayState(new UiResourceStore());
		_time = new FakeTimeProvider();
		_visibility = new FakeVisibility();
		_variables = new FakeScriptVariables();
		_runner = new FakeScriptRunner(_variables);
		_log = new CountingSink();
		_pause = new DeckPauseState();
		_hostLock = new FakeHostLockState();
		_services = new ServiceCollection()
			.AddSingleton<IDeckPauseState>(_pause)
			.AddSingleton<IHostLockState>(_hostLock)
			.AddScoped<ILabelTextService>(_ => new FakeScriptLabelService())
			.AddScoped<IScriptRunner>(_ => _runner)
			.AddScoped<IVariableService>(_ => _variables)
			.BuildServiceProvider();
		_config = ScriptConfig(_scriptA, 5);
	}

	[TearDown]
	public async Task TearDown()
	{
		_runner.ReleaseAll();
		_display.Dispose();
		await _services.DisposeAsync();
	}

	[Test]
	public async Task The_script_runs_at_once_and_then_once_per_interval()
	{
		_variables.Outputs[_scriptA] = "72";
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		await WaitForAsync(() => _runner.CallCount == 1 && _runner.Running == 0);

		_time.Advance(TimeSpan.FromSeconds(4));
		await Task.Delay(100);
		Assert.That(_runner.CallCount, Is.EqualTo(1));

		_time.Advance(TimeSpan.FromSeconds(1));
		await WaitForAsync(() => _runner.CallCount == 2);

		Assert.That(_runner.CallCount, Is.EqualTo(2));
	}

	[Test]
	public async Task The_script_output_is_shown_through_the_script_template()
	{
		_variables.Outputs[_scriptA] = "72";
		_config = ScriptConfig(_scriptA, 5, "{{ script }} C");
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		await WaitForAsync(() => _display.Text.Peek() == "72 C");

		Assert.That(_display.Text.Peek(), Is.EqualTo("72 C"));
	}

	[Test]
	public async Task An_empty_script_output_shows_the_empty_text()
	{
		_variables.Outputs[_scriptA] = "";
		_config = ScriptConfig(_scriptA, 5, emptyText: "sin datos");
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		await WaitForAsync(() => _display.Text.Peek() == "sin datos");

		Assert.That(_display.Text.Peek(), Is.EqualTo("sin datos"));
	}

	[Test]
	public async Task No_script_runs_while_the_session_is_at_rest_and_one_runs_on_leaving_rest()
	{
		_visibility.Visible = false;
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		_time.Advance(TimeSpan.FromSeconds(5));
		await Task.Delay(150);
		Assert.That(_runner.CallCount, Is.Zero);

		_visibility.Visible = true;
		_visibility.RaiseRestEnded();
		await WaitForAsync(() => _runner.CallCount == 1);

		Assert.That(_runner.CallCount, Is.EqualTo(1));
	}

	[Test]
	public async Task The_script_runs_at_once_when_a_client_attaches_to_a_hidden_session()
	{
		_visibility.Visible = false;
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		await Task.Delay(100);
		Assert.That(_runner.CallCount, Is.Zero);

		_visibility.Visible = true;
		_visibility.RaiseAttached();
		await WaitForAsync(() => _runner.CallCount == 1 && _runner.Running == 0);

		Assert.That(_runner.CallCount, Is.EqualTo(1));
	}

	[Test]
	public async Task An_attach_to_a_session_already_visible_does_not_run_the_script_again()
	{
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		await WaitForAsync(() => _runner.CallCount == 1 && _runner.Running == 0);

		_visibility.RaiseAttached();
		await Task.Delay(150);

		Assert.That(_runner.CallCount, Is.EqualTo(1));
	}

	[Test]
	public async Task An_attach_while_a_run_is_going_does_not_overlap_it()
	{
		_visibility.Visible = false;
		_runner.Block = true;
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		_visibility.Visible = true;
		_visibility.RaiseAttached();
		await WaitForAsync(() => _runner.Running == 1);

		_visibility.RaiseAttached();
		await Task.Delay(150);

		Assert.That(_runner.CallCount, Is.EqualTo(1));
	}

	[Test]
	public async Task The_script_runs_for_the_widget_that_shows_it()
	{
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		await WaitForAsync(() => _runner.CallCount == 1 && _runner.Running == 0);

		Assert.That(_runner.OwnerWidgetIds, Is.EqualTo(new[] { WidgetId }));
	}

	[Test]
	public async Task A_session_that_is_never_visible_never_runs_the_script()
	{
		_visibility.Visible = false;
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		for (var tick = 0; tick < 3; tick++)
		{
			_time.Advance(TimeSpan.FromSeconds(5));
		}

		await Task.Delay(150);

		Assert.That(_runner.CallCount, Is.Zero);
		Assert.That(_visibility.Checked, Is.EqualTo(HostSessionId));
	}

	[Test]
	public async Task A_run_still_going_skips_the_tick_and_the_rest_trigger()
	{
		_runner.Block = true;
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		await WaitForAsync(() => _runner.Running == 1);

		_visibility.RaiseRestEnded();
		_time.Advance(TimeSpan.FromSeconds(5));
		await Task.Delay(150);

		Assert.That(_runner.CallCount, Is.EqualTo(1));
	}

	[Test]
	public async Task Two_displays_of_the_same_script_never_run_it_at_the_same_time()
	{
		_runner.Block = true;
		using var otherDisplay = new ActionButtonDisplayState(new UiResourceStore());
		var first = CreateDriver();
		var second = CreateDriver(otherDisplay);

		first.Sync(false);
		first.BindHostSession(HostSessionId);
		second.Sync(false);
		second.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		await WaitForAsync(() => _runner.Running == 1);
		await Task.Delay(150);

		Assert.Multiple(() =>
		{
			Assert.That(_runner.Running, Is.EqualTo(1));
			Assert.That(_runner.CallCount, Is.EqualTo(1));
		});

		_runner.Release(0);
		await WaitForAsync(() => _runner.CallCount == 2);
		Assert.That(_runner.CallCount, Is.EqualTo(2));

		_runner.ReleaseAll();
		await first.DisposeAsync();
		await second.DisposeAsync();

		Assert.That(ActionButtonScriptLoop.ScriptGateCount, Is.Zero);
	}

	// The run timeout counts the run itself, not the wait for another Display of the same script.
	[Test]
	public async Task Waiting_for_the_script_gate_does_not_eat_the_run_timeout()
	{
		_runner.Block = true;
		using var otherDisplay = new ActionButtonDisplayState(new UiResourceStore());
		var first = CreateDriver();
		var second = CreateDriver(otherDisplay);

		first.Sync(false);
		first.BindHostSession(HostSessionId);
		second.Sync(false);
		second.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		await WaitForAsync(() => _runner.Running == 1);

		_time.Advance(TimeSpan.FromSeconds(4));
		_runner.Release(0);
		await WaitForAsync(() => _runner.CallCount == 2 && _runner.Running == 1);

		_time.Advance(TimeSpan.FromSeconds(1));
		await Task.Delay(100);

		Assert.That(_runner.Tokens[1].IsCancellationRequested, Is.False);

		_runner.ReleaseAll();
		await first.DisposeAsync();
		await second.DisposeAsync();
	}

	[Test]
	public async Task No_script_runs_while_the_deck_is_paused_and_it_runs_again_once_resumed()
	{
		_pause.SetPaused(true);
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		_time.Advance(TimeSpan.FromSeconds(5));
		await Task.Delay(150);
		Assert.That(_runner.CallCount, Is.Zero);

		_pause.SetPaused(false);
		_time.Advance(TimeSpan.FromSeconds(5));
		await WaitForAsync(() => _runner.CallCount == 1);

		Assert.That(_runner.CallCount, Is.EqualTo(1));
	}

	[Test]
	public async Task No_script_runs_while_the_session_of_the_pc_is_locked()
	{
		_hostLock.IsLocked = true;
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		_time.Advance(TimeSpan.FromSeconds(5));
		await Task.Delay(150);

		Assert.That(_runner.CallCount, Is.Zero);
	}

	[Test]
	public async Task A_paused_run_keeps_the_last_value()
	{
		_variables.Outputs[_scriptA] = "72";
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		await WaitForAsync(() => _display.Text.Peek() == "72");

		_runner.Status = FlowExecutionStatus.Paused;
		_variables.Outputs[_scriptA] = "99";
		_time.Advance(TimeSpan.FromSeconds(5));
		await WaitForAsync(() => _runner.CallCount == 2 && _runner.Running == 0);
		await Task.Delay(100);

		Assert.That(_display.Text.Peek(), Is.EqualTo("72"));
	}

	[Test]
	public async Task A_slow_run_is_cancelled_once_it_exceeds_the_interval()
	{
		_runner.Block = true;
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		await WaitForAsync(() => _runner.Running == 1);
		Assert.That(_runner.Tokens[0].IsCancellationRequested, Is.False);

		_time.Advance(TimeSpan.FromSeconds(5));
		await WaitForAsync(() => _runner.Running == 0);

		Assert.That(_runner.Tokens[0].IsCancellationRequested, Is.True);
		Assert.That(_runner.Running, Is.Zero);
	}

	[Test]
	public async Task A_result_that_arrives_after_the_script_changed_is_discarded()
	{
		_runner.Block = true;
		_runner.IgnoreCancellation = true;
		_variables.Outputs[_scriptA] = "old";
		_variables.Outputs[_scriptB] = "new";
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		await WaitForAsync(() => _runner.Running == 1);

		_config = ScriptConfig(_scriptB, 5);
		driver.Sync(true);
		_runner.Release(0);
		await WaitForAsync(() => _runner.CallCount == 2 || _display.Text.Peek() == "old");
		_time.Advance(TimeSpan.Zero);
		await WaitForAsync(() => _runner.CallCount == 2);

		Assert.That(_display.Text.Peek(), Is.Not.EqualTo("old"));
		Assert.That(_runner.ScriptIds[1], Is.EqualTo(_scriptB));

		_runner.Release(1);
		await WaitForAsync(() => _display.Text.Peek() == "new");

		Assert.That(_display.Text.Peek(), Is.EqualTo("new"));
	}

	[Test]
	public async Task Disposing_the_driver_stops_the_timer_the_subscription_and_the_run_in_flight()
	{
		_runner.Block = true;
		var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		await WaitForAsync(() => _runner.Running == 1);

		await driver.DisposeAsync();
		_time.Advance(TimeSpan.FromSeconds(5));
		_visibility.RaiseRestEnded();
		await Task.Delay(150);

		Assert.Multiple(() =>
		{
			Assert.That(_time.ActiveTimerCount, Is.Zero);
			Assert.That(_visibility.Subscriptions, Is.Zero);
			Assert.That(_runner.Tokens[0].IsCancellationRequested, Is.True);
			Assert.That(_runner.CallCount, Is.EqualTo(1));
		});
	}

	[Test]
	public async Task Without_the_host_session_id_no_timer_starts()
	{
		await using var driver = CreateDriver();

		driver.Sync(true);
		_time.Advance(TimeSpan.FromSeconds(5));
		await Task.Delay(100);

		Assert.That(_time.ActiveTimerCount, Is.Zero);
		Assert.That(_runner.CallCount, Is.Zero);
	}

	[Test]
	public async Task A_display_on_variables_costs_no_timer()
	{
		_config = Config(new { preset = "display", displayMode = "value", displayValue = "{{ script }}" });
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);

		Assert.That(_time.ActiveTimerCount, Is.Zero);
		Assert.That(_visibility.Subscriptions, Is.Zero);
	}

	[Test]
	public async Task Switching_the_source_back_to_variables_stops_the_script()
	{
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		Assert.That(_time.ActiveTimerCount, Is.EqualTo(1));

		_config = Config(new
		{
			preset = "display",
			displayMode = "value",
			displayValue = "{{ script }}",
			displaySource = "variables",
			scriptId = _scriptA.ToString(),
		});
		driver.Sync(true);
		_time.Advance(TimeSpan.FromSeconds(5));
		await Task.Delay(100);

		Assert.Multiple(() =>
		{
			Assert.That(_time.ActiveTimerCount, Is.Zero);
			Assert.That(_visibility.Subscriptions, Is.Zero);
			Assert.That(_runner.CallCount, Is.Zero);
		});
	}

	[Test]
	public async Task Changing_the_interval_restarts_the_timer_on_the_new_interval()
	{
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		await WaitForAsync(() => _runner.CallCount == 1 && _runner.Running == 0);

		_config = ScriptConfig(_scriptA, 30);
		driver.Sync(true);
		_time.Advance(TimeSpan.Zero);
		await WaitForAsync(() => _runner.CallCount == 2 && _runner.Running == 0);

		_time.Advance(TimeSpan.FromSeconds(5));
		await Task.Delay(100);

		Assert.That(_runner.CallCount, Is.EqualTo(2));
		Assert.That(_time.ActiveTimerCount, Is.EqualTo(1));
	}

	[Test]
	public async Task A_failing_script_shows_the_empty_text_and_is_logged_once()
	{
		_runner.Status = FlowExecutionStatus.Failed;
		_config = ScriptConfig(_scriptA, 5, emptyText: "sin datos");
		await using var driver = CreateDriver();

		driver.Sync(false);
		driver.BindHostSession(HostSessionId);
		_time.Advance(TimeSpan.Zero);
		await WaitForAsync(() => _runner.CallCount == 1 && _runner.Running == 0);
		_time.Advance(TimeSpan.FromSeconds(5));
		await WaitForAsync(() => _runner.CallCount == 2 && _runner.Running == 0);
		await WaitForAsync(() => _display.Text.Peek() == "sin datos");

		Assert.Multiple(() =>
		{
			Assert.That(_display.Text.Peek(), Is.EqualTo("sin datos"));
			Assert.That(_log.Warnings, Is.EqualTo(1));
		});
	}

	[TestCase(5, 5)]
	[TestCase(30, 30)]
	[TestCase(60, 60)]
	[TestCase(300, 300)]
	[TestCase(10, 30)]
	[TestCase(null, 30)]
	public void The_script_interval_is_one_of_the_allowed_values_or_thirty_seconds(int? stored, int expected)
	{
		var data = Config(new
		{
			preset = "display",
			displaySource = "script",
			scriptId = _scriptA.ToString(),
			scriptIntervalSeconds = stored,
		});

		Assert.That(data.DisplayScriptInterval, Is.EqualTo(TimeSpan.FromSeconds(expected)));
	}

	[Test]
	public void The_script_id_applies_only_to_a_display_whose_source_is_script()
	{
		Assert.Multiple(() =>
		{
			Assert.That(ScriptConfig(_scriptA, 5).DisplayScriptId, Is.EqualTo(_scriptA));
			Assert.That(Config(new { preset = "display", displaySource = "variables", scriptId = _scriptA.ToString() })
					.DisplayScriptId,
				Is.Null);
			Assert.That(Config(new { displaySource = "script", scriptId = _scriptA.ToString() }).DisplayScriptId,
				Is.Null);
			Assert.That(Config(new { preset = "display", displaySource = "script", scriptId = "nope" }).DisplayScriptId,
				Is.Null);
		});
	}

	private ActionButtonDisplayDriver CreateDriver(ActionButtonDisplayState? display = null)
	{
		return new ActionButtonDisplayDriver(display ?? _display,
			new WidgetRenderSignals(),
			_services.GetRequiredService<IServiceScopeFactory>(),
			() => _config,
			WidgetId,
			apply => apply(),
			_time,
			_visibility,
			new LoggerConfiguration().MinimumLevel.Debug().WriteTo.Sink(_log).CreateLogger());
	}

	private static ActionButtonWidgetData ScriptConfig(
		Guid scriptId,
		int interval,
		string displayValue = "{{ script }}",
		string? emptyText = null)
	{
		return Config(new
		{
			preset = "display",
			displayMode = "value",
			displayValue,
			emptyText,
			displaySource = "script",
			scriptId = scriptId.ToString(),
			scriptIntervalSeconds = interval,
		});
	}

	private static ActionButtonWidgetData Config(object data)
	{
		return ActionButtonWidgetData.Parse(JsonSerializer.SerializeToElement(data));
	}

	private static async Task WaitForAsync(Func<bool> condition)
	{
		var deadline = DateTime.UtcNow.AddSeconds(10);

		while (!condition() && DateTime.UtcNow < deadline)
		{
			await Task.Delay(20);
		}
	}

	private sealed class FakeVisibility : IUiSessionVisibility
	{
		private readonly List<Action> _callbacks = [];
		private readonly List<Action> _attached = [];
		private readonly Lock _gate = new();

		public volatile bool Visible = true;

		public string? Checked { get; private set; }

		public int Subscriptions
		{
			get
			{
				lock (_gate)
				{
					return _callbacks.Count + _attached.Count;
				}
			}
		}

		public bool IsVisible(string sessionId)
		{
			Checked = sessionId;

			return Visible;
		}

		public IDisposable SubscribeRestEnded(string sessionId, Action callback)
		{
			lock (_gate)
			{
				_callbacks.Add(callback);
			}

			return new Unsubscribe(() =>
			{
				lock (_gate)
				{
					_callbacks.Remove(callback);
				}
			});
		}

		public IDisposable SubscribeAttached(string sessionId, Action callback)
		{
			lock (_gate)
			{
				_attached.Add(callback);
			}

			return new Unsubscribe(() =>
			{
				lock (_gate)
				{
					_attached.Remove(callback);
				}
			});
		}

		public void RaiseAttached()
		{
			Action[] callbacks;

			lock (_gate)
			{
				callbacks = [.. _attached];
			}

			foreach (var callback in callbacks)
			{
				callback();
			}
		}

		public void RaiseRestEnded()
		{
			Action[] callbacks;

			lock (_gate)
			{
				callbacks = [.. _callbacks];
			}

			foreach (var callback in callbacks)
			{
				callback();
			}
		}

		private sealed class Unsubscribe(Action action) : IDisposable
		{
			public void Dispose()
			{
				action();
			}
		}
	}

	/// <summary>Records each run. A run either completes at once (writing the script's output) or, with
	/// <see cref="Block" />, waits for <see cref="Release" /> or its cancellation.</summary>
	private sealed class FakeScriptRunner(FakeScriptVariables variables) : IScriptRunner
	{
		private readonly List<TaskCompletionSource> _gates = [];
		private readonly Lock _gate = new();
		private int _running;

		public volatile bool Block;

		public volatile bool IgnoreCancellation;

		public FlowExecutionStatus Status { get; set; } = FlowExecutionStatus.Succeeded;

		public List<CancellationToken> Tokens { get; } = [];

		public List<Guid> ScriptIds { get; } = [];

		public List<string?> OwnerWidgetIds { get; } = [];

		public int CallCount
		{
			get
			{
				lock (_gate)
				{
					return ScriptIds.Count;
				}
			}
		}

		public int Running => Volatile.Read(ref _running);

		public async Task<FlowExecutionResult> RunAsync(
			Guid scriptId,
			string? originClientId,
			CancellationToken cancellationToken,
			int inheritedDepth = 0,
			IReadOnlyDictionary<string, object?>? inputs = null,
			string? ownerWidgetId = null)
		{
			var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

			lock (_gate)
			{
				ScriptIds.Add(scriptId);
				OwnerWidgetIds.Add(ownerWidgetId);
				Tokens.Add(cancellationToken);
				_gates.Add(release);
			}

			Interlocked.Increment(ref _running);

			try
			{
				if (Block)
				{
					if (IgnoreCancellation)
					{
						await release.Task;
					}
					else
					{
						await release.Task.WaitAsync(cancellationToken);
					}
				}

				variables.Written[scriptId] = variables.Outputs.GetValueOrDefault(scriptId);

				return new FlowExecutionResult
				{
					ExecutionId = Guid.NewGuid(),
					Status = Status,
					ErrorCode = Status == FlowExecutionStatus.Failed ? "ScriptNotFound" : null,
				};
			}
			finally
			{
				Interlocked.Decrement(ref _running);
			}
		}

		public void Release(int call)
		{
			lock (_gate)
			{
				_gates[call].TrySetResult();
			}
		}

		public void ReleaseAll()
		{
			lock (_gate)
			{
				foreach (var gate in _gates)
				{
					gate.TrySetResult();
				}
			}
		}
	}

	/// <summary>Serves the Script-scope <c>output</c> variable a finished run wrote.</summary>
	private sealed class FakeScriptVariables : IVariableService
	{
		public ConcurrentDictionary<Guid, string?> Outputs { get; } = new();

		public ConcurrentDictionary<Guid, string?> Written { get; } = new();

		public Task<IReadOnlyList<VariableEntity>> GetByScope(VariableScope scope, string? scopeRefId)
		{
			IReadOnlyList<VariableEntity> found = [];

			if (scope == VariableScope.Script
			    && Guid.TryParse(scopeRefId, out var id)
			    && Written.TryGetValue(id, out var value)
			    && value is not null)
			{
				found =
				[
					new VariableEntity
					{
						Name = "output",
						Scope = VariableScope.Script,
						ScopeRefId = scopeRefId,
						Type = VariableType.Text,
						Classification = VariableClassification.User,
						Value = value,
					},
				];
			}

			return Task.FromResult(found);
		}

		public Task<IReadOnlyList<VariableEntity>> GetAll() => throw new NotSupportedException();

		public Task<VariableEntity?> GetById(Guid id) => throw new NotSupportedException();

		public Task<VariableEntity?> Resolve(string name, VariableScope contextScope, string? contextScopeRefId) =>
			throw new NotSupportedException();

		public Task<VariableEntity?> Resolve(string name, VariableScopeChain chain) =>
			throw new NotSupportedException();

		public Task<Result<VariableEntity, VariableError>> CreateUserVariable(
			string name,
			VariableScope scope,
			string? scopeRefId,
			VariableType type,
			object? initialValue,
			int? decimalPlaces,
			VariableFileSource? fileSource = null,
			VariableTemplateSource? templateSource = null) => throw new NotSupportedException();

		public Task<Result<VariableEntity, VariableError>> SetValue(
			Guid id,
			object? value,
			CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<Result<VariableEntity, VariableError>> UpdateUserVariable(
			Guid id,
			string? name,
			int? decimalPlaces,
			VariableFileSource? fileSource = null,
			VariableTemplateSource? templateSource = null) => throw new NotSupportedException();

		public Task<Result<VariableError>> DeleteUserVariable(Guid id) => throw new NotSupportedException();

		public Task<Result<VariableEntity, VariableError>> CreateIntegrationVariable(
			string integrationId,
			string name,
			VariableScope scope,
			string? scopeRefId,
			VariableType type,
			object? initialValue,
			int? decimalPlaces,
			string? definitionId = null,
			VariableDeclaration? declaration = null,
			VariableUpdateMode updateMode = VariableUpdateMode.Polled,
			bool publishedByHost = false) => throw new NotSupportedException();

		public Task<Result<VariableEntity, VariableError>> MaterializeCatalogVariable(
			string integrationId,
			string resourceId,
			string name,
			VariableType type,
			int? decimalPlaces,
			VariableDeclaration? declaration = null) => throw new NotSupportedException();

		public Task<VariableEntity?> GetByDefinition(QualifiedId definitionId) => throw new NotSupportedException();

		public Task<Result<VariableEntity, VariableError>> ReportIntegrationVariableValue(
			string integrationId,
			Guid id,
			object? value,
			VariableBounds? bounds = null) => throw new NotSupportedException();

		public Task<Result<VariableError>> SetIntegrationVariableAvailability(
			string integrationId,
			Guid id,
			bool available) => throw new NotSupportedException();

		public Task<Result<VariableError>> DeleteIntegrationVariable(string integrationId, Guid id) =>
			throw new NotSupportedException();

		public Task<IReadOnlyList<VariableEntity>> GetByOwnerIntegration(string integrationId) =>
			throw new NotSupportedException();

		public Task DeleteByScopeInstance(VariableScope scope, string scopeRefId) =>
			throw new NotSupportedException();

		public Task UpsertWidgetVariable(
			VariableScope scope,
			string scopeRefId,
			string name,
			VariableType type,
			object? value) => throw new NotSupportedException();

		public Task RemoveWidgetVariable(VariableScope scope, string scopeRefId, string name) =>
			throw new NotSupportedException();
	}

	/// <summary>Replaces <c>{{ script }}</c> with the output, the way the real service exposes it.</summary>
	private sealed class FakeScriptLabelService : ILabelTextService
	{
		public Task<LabelTexts> ResolveTexts(Guid widgetId, string state, CancellationToken cancellationToken = default)
		{
			throw new NotSupportedException();
		}

		public Task<string?> ResolvePreview(LabelImagePreviewRequest request, CancellationToken cancellationToken = default)
		{
			return Task.FromResult<string?>(request.Label);
		}

		public Task<string?> ResolveScriptPreview(
			LabelImagePreviewRequest request,
			string? scriptOutput,
			CancellationToken cancellationToken = default)
		{
			var rendered = (request.Label ?? string.Empty).Replace("{{ script }}", scriptOutput ?? string.Empty);

			return Task.FromResult<string?>(string.IsNullOrWhiteSpace(rendered) ? null : rendered);
		}
	}

	private sealed class CountingSink : ILogEventSink
	{
		private int _warnings;

		public int Warnings => Volatile.Read(ref _warnings);

		public void Emit(LogEvent logEvent)
		{
			if (logEvent.Level >= LogEventLevel.Warning)
			{
				Interlocked.Increment(ref _warnings);
			}
		}
	}
}
