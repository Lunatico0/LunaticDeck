using MacroDeckHost.Integrations.LunaticBattery.Actions;
using MacroDeck.Localization;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.Batteries;
using MacroDeck.Sdk.Logging;
using MacroDeck.Sdk.Ui;
using MacroDeck.Sdk.Variables;
using MacroDeck.Sdk.Widgets;
using MacroDeckHost.Integrations.LunaticBattery.Models;
using MacroDeckHost.Integrations.LunaticBattery.Protocol;
using MacroDeckHost.Integrations.LunaticBattery.Providers;
using MacroDeckHost.Integrations.LunaticBattery.Variables;
using MacroDeckHost.Integrations.LunaticBattery.Widgets;
using MacroDeckHost.Localization;
using Serilog;

namespace MacroDeckHost.Integrations.LunaticBattery;

// Reads the "lunatic-battery" named pipe Lunatic Battery serves: it never writes, it takes one JSON line at a
// time, each a full snapshot that replaces the last one. While connected there is exactly one pending read and
// no timer. When the pipe is not there or closes, the state turns "not open" and it tries again after 5, 10,
// 20 and 40 seconds, then once a minute; a connection resets the wait.
[MacroDeckIntegration]
public sealed class LunaticBatteryIntegration
	: IIntegration, IVariableProvider, IBatteryProvider, IWidgetTypeProvider, IUiProvider, IBatteryWidgetSource,
		IDisposable
{
	public const string IntegrationId = "app.codebypittana.lunatic-battery";

	private readonly string _pipeName;
	private readonly Func<string, CancellationToken, Task<Stream>> _open;
	private readonly TimeProvider _time;
	private readonly ILogger? _logger;
	private readonly Lock _lock = new();
	private readonly BatteryUiProvider _ui;
	private readonly BatteryCatalog _catalog = new();

	private CancellationTokenSource? _stop;
	private IVariableApi? _api;
	private Task? _loop;
	private BatterySnapshot _current = BatterySnapshot.NotOpen;
	private BatteryReadings _readings = BatteryReadings.Empty;
	private IReadOnlyList<VariableDefinition> _declared = BatteryVariables.Definitions(BatteryReadings.Empty);
	private EventHandler? _changed;

	public LunaticBatteryIntegration()
		: this(BatteryPipe.DefaultName, BatteryPipe.OpenAsync, TimeProvider.System)
	{
	}

	internal LunaticBatteryIntegration(
		string pipeName,
		Func<string, CancellationToken, Task<Stream>> open,
		TimeProvider time,
		ILogger? logger = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);
		ArgumentNullException.ThrowIfNull(open);
		ArgumentNullException.ThrowIfNull(time);

		_pipeName = pipeName;
		_open = open;
		_time = time;
		_logger = logger;
		_ui = new BatteryUiProvider(this);
	}

	public IReadOnlyList<UiSurfaceDeclaration> Surfaces => _ui.Surfaces;

	event EventHandler? IBatteryWidgetSource.Changed
	{
		add
		{
			lock (_lock)
			{
				_changed += value;
			}
		}
		remove
		{
			lock (_lock)
			{
				_changed -= value;
			}
		}
	}

	BatterySnapshot IBatteryWidgetSource.Current => Current;

	public string Id => IntegrationId;
	public LocalizedText Name => AppStrings.Integrations.LunaticBattery.Name();
	public string Version => "1.0.0";
	public IReadOnlyList<IActionDefinition> Actions { get; } = [new ShowDevicesActionDefinition()];
	public bool IsInitialized { get; private set; }

	// One variable per visible device seen so far, plus the lowest. A device that leaves the snapshot, or every
	// device while Lunatic Battery is not open, keeps its last value; a device the user hides loses its variable.
	public IReadOnlyList<VariableDefinition> Variables
	{
		get
		{
			lock (_lock)
			{
				return _declared;
			}
		}
	}

	internal BatterySnapshot Current
	{
		get
		{
			lock (_lock)
			{
				return _current;
			}
		}
	}

	internal bool IsRunning
	{
		get
		{
			lock (_lock)
			{
				return _loop is not null;
			}
		}
	}

	private ILogger Logger => _logger ?? IntegrationLog.For<LunaticBatteryIntegration>(IntegrationId);

	public Task InitializeAsync(IWidgetTypeProviderContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		return context.RegisterWidgetTypeAsync(BatteryWidgetType.Descriptor(), cancellationToken);
	}

	public IReadOnlyList<WidgetTypeDescriptor> GetWidgetTypes()
	{
		return [BatteryWidgetType.Descriptor()];
	}

	public Task<IUiSession?> CreateSessionAsync(UiSessionRequest request, CancellationToken cancellationToken)
	{
		return _ui.CreateSessionAsync(request, cancellationToken);
	}

	async Task IBatteryProvider.InitializeAsync(IBatteryProviderContext context, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(context);

		await _catalog.AttachAsync(context, Current, cancellationToken).ConfigureAwait(false);
		// A snapshot that landed while attaching is applied too; only what changed is published.
		await _catalog.ApplyAsync(Current, cancellationToken).ConfigureAwait(false);
	}

	Task IBatteryProvider.ShutdownAsync(CancellationToken cancellationToken)
	{
		return _catalog.DetachAsync(cancellationToken);
	}

	public async Task InitializeAsync(IIntegrationContext context)
	{
		ArgumentNullException.ThrowIfNull(context);

		IsInitialized = true;
		// The loop runs in the background: nothing here may hold up the host starting.
		await StartAsync(context.Variables).ConfigureAwait(false);
	}

	public async Task ShutdownAsync()
	{
		await StopAsync().ConfigureAwait(false);
		IsInitialized = false;
	}

	internal Task StartAsync(IVariableApi? variables)
	{
		lock (_lock)
		{
			if (_loop is not null)
			{
				return Task.CompletedTask;
			}

			_api = variables;
			_stop = new CancellationTokenSource();
			var token = _stop.Token;
			_loop = Task.Run(() => RunAsync(token), CancellationToken.None);
		}

		return Task.CompletedTask;
	}

	internal async Task StopAsync()
	{
		Task? loop;
		CancellationTokenSource? stop;
		EventHandler? changed;
		lock (_lock)
		{
			loop = _loop;
			stop = _stop;
			_loop = null;
			_stop = null;
			_api = null;
			changed = _current.IsOpen ? _changed : null;
			_current = BatterySnapshot.NotOpen;
		}

		changed?.Invoke(this, EventArgs.Empty);

		if (stop is not null)
		{
			await stop.CancelAsync().ConfigureAwait(false);
		}

		if (loop is not null)
		{
			await loop.ConfigureAwait(false);
			await ApplyCatalogAsync(BatterySnapshot.NotOpen, CancellationToken.None).ConfigureAwait(false);
		}

		stop?.Dispose();
	}

	public ValueTask<VariableReading> ReadAsync(string localId, CancellationToken cancellationToken = default)
	{
		BatteryReadings readings;
		lock (_lock)
		{
			readings = _readings;
		}

		return ValueTask.FromResult(BatteryVariables.Read(readings, localId));
	}

	public void Dispose()
	{
		StopAsync().GetAwaiter().GetResult();
		_catalog.Dispose();
	}

	private async Task RunAsync(CancellationToken token)
	{
		var failures = 0;
		while (!token.IsCancellationRequested)
		{
			try
			{
				var stream = await _open(_pipeName, token).ConfigureAwait(false);
				await using (stream.ConfigureAwait(false))
				{
					// No hello: the protocol makes it optional, and Lunatic Battery serves the pipe with zero-size
					// buffers and never reads, so a first write would wait forever and no snapshot would arrive.
					failures = 0;

					var reader = new BatteryLineReader(stream);
					while (await reader.ReadLineAsync(token).ConfigureAwait(false) is { } line)
					{
						// Unknown types, unknown versions and garbage are skipped; the connection stays.
						if (BatteryProtocol.Parse(line) is { } snapshot)
						{
							await PublishAsync(snapshot, token).ConfigureAwait(false);
						}
					}
				}

				Logger.Debug("The Lunatic Battery pipe closed; connecting again with backoff");
			}
			catch (OperationCanceledException) when (token.IsCancellationRequested)
			{
				return;
			}
			catch (BatteryLineTooLongException ex)
			{
				// The connection ends on the first such line, so this is logged once per connection.
				Logger.Warning(ex, "Lunatic Battery sent a line over the limit; closing the pipe and connecting again with backoff");
			}
			catch (Exception ex)
			{
				if (failures == 0)
				{
					Logger.Debug(ex, "Lunatic Battery is not open; trying again with backoff");
				}
			}

			failures++;
			try
			{
				await PublishAsync(BatterySnapshot.NotOpen, token).ConfigureAwait(false);
				await Task.Delay(BatteryBackoff.Delay(failures), _time, token).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (token.IsCancellationRequested)
			{
				return;
			}
		}
	}

	private async Task PublishAsync(BatterySnapshot snapshot, CancellationToken token)
	{
		// Only the loop publishes, one snapshot at a time, so the readings cannot move between the two locks.
		IVariableApi? api;
		BatteryReadings readings;
		IReadOnlyList<VariableDefinition> before;
		IReadOnlyList<VariableDefinition> after;
		lock (_lock)
		{
			if (token.IsCancellationRequested || _current == snapshot)
			{
				return;
			}

			readings = _readings.Next(snapshot);
			before = _declared;
			after = BatteryVariables.Definitions(readings);
			_declared = after;
			api = _api;
		}

		// The set is declared before the new readings exist, so the host never polls a name it does not know.
		var gone = Gone(before, after);
		if (api is not null && !Key(before).SequenceEqual(Key(after)))
		{
			await CallAsync(() => api.NotifyDeclarationsChangedAsync(token), token).ConfigureAwait(false);
			foreach (var name in gone)
			{
				await CallAsync(async () =>
				{
					if (await api.GetByNameAsync(name).ConfigureAwait(false) is { } handle)
					{
						await api.DeleteAsync(handle.Id).ConfigureAwait(false);
					}
				}, token).ConfigureAwait(false);
			}
		}

		IReadOnlyList<string> changed;
		EventHandler? widgets;
		lock (_lock)
		{
			if (token.IsCancellationRequested)
			{
				return;
			}

			changed = BatteryVariables.Changed(_readings, readings, [.. before, .. after]);
			_readings = readings;
			_current = snapshot;
			widgets = _changed;
		}

		widgets?.Invoke(this, EventArgs.Empty);

		if (api is not null && changed.Count > 0)
		{
			await CallAsync(() => api.RequestDefinitionRefreshAsync(changed, token), token).ConfigureAwait(false);
		}

		await ApplyCatalogAsync(snapshot, token).ConfigureAwait(false);
	}

	private async Task ApplyCatalogAsync(BatterySnapshot snapshot, CancellationToken token)
	{
		await CallAsync(() => _catalog.ApplyAsync(snapshot, token), token).ConfigureAwait(false);
	}

	// A host call that fails is logged and skipped: the pipe connection stays.
	private async Task CallAsync(Func<Task> call, CancellationToken token)
	{
		try
		{
			await call().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex)
		{
			Logger.Debug(ex, "A Lunatic Battery update did not reach the host");
		}
	}

	private static IEnumerable<string> Key(IReadOnlyList<VariableDefinition> definitions)
	{
		// Order does not count: a device that leaves and comes back moves in the list but declares nothing new.
		return definitions.Select(definition => definition.Name + "\n" + definition.DisplayName).Order(StringComparer.Ordinal);
	}

	private static List<string> Gone(IReadOnlyList<VariableDefinition> before, IReadOnlyList<VariableDefinition> after)
	{
		var kept = after.Select(definition => definition.Name).OfType<string>().ToHashSet(StringComparer.Ordinal);
		return [.. before.Select(definition => definition.Name).OfType<string>().Where(name => !kept.Contains(name))];
	}
}
