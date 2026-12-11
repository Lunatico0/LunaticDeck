using MacroDeck.Localization;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.Logging;
using MacroDeck.Sdk.Variables;
using MacroDeckHost.Localization;
using Serilog;
using MacroDeckHost.Integrations.LunaticSonar.Actions;
using MacroDeckHost.Integrations.LunaticSonar.Models;
using MacroDeckHost.Integrations.LunaticSonar.Protocol;

namespace MacroDeckHost.Integrations.LunaticSonar;

// Reads and sets the SteelSeries Sonar channel volumes (classic mode) as four writable percent variables.
// Without coreProps.json it opens no connection and no timer. With it, one light poll every 2 s while Sonar
// answers, and a growing backoff up to a minute while it does not.
[MacroDeckIntegration(Platforms = MacroDeckPlatform.Windows)]
public sealed class LunaticSonarIntegration : IIntegration, IVariableProvider, IDisposable
{
	public const string IntegrationId = "app.codebypittana.lunatic-sonar";

	internal static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);
	internal static readonly TimeSpan WriteInterval = TimeSpan.FromMilliseconds(50);

	// The host also reads eager variables on this interval; the 2 s poll is what keeps them fresh.
	private static readonly TimeSpan HostRefreshInterval = TimeSpan.FromSeconds(30);

	private readonly Func<string?> _readCoreProps;
	private readonly Func<HttpMessageHandler> _ggHandler;
	private readonly Func<HttpMessageHandler> _webHandler;
	private readonly TimeProvider _time;
	private readonly ILogger? _logger;
	private readonly Lock _lock = new();
	private readonly Dictionary<SonarChannel, int> _values = [];

	private SonarClient? _client;
	private SonarWriteCoalescer? _writer;
	private ITimer? _timer;
	private CancellationTokenSource? _stop;
	private IVariableApi? _api;
	private Uri? _web;
	private SonarMode? _mode;
	private int _failures;
	private bool _streamWarned;
	private Task? _cycle;

	public LunaticSonarIntegration()
		: this(ReadCoreProps, SonarHttpHandlers.CreateGg, SonarHttpHandlers.CreateWeb, TimeProvider.System)
	{
	}

	internal LunaticSonarIntegration(
		Func<string?> readCoreProps,
		Func<HttpMessageHandler> ggHandler,
		Func<HttpMessageHandler> webHandler,
		TimeProvider time,
		ILogger? logger = null)
	{
		_readCoreProps = readCoreProps;
		_ggHandler = ggHandler;
		_webHandler = webHandler;
		_time = time;
		_logger = logger;
		Variables = [.. SonarChannels.All.Select(Definition)];
		SonarOutputReader outputs = new(time);
		Actions =
		[
			new SetOutputActionDefinition(CurrentTarget, () => Logger),
			new CycleOutputActionDefinition(CurrentTarget, outputs, () => Logger)
		];
	}

	public string Id => IntegrationId;
	public LocalizedText Name => AppStrings.Integrations.LunaticSonar.Name();
	public string Version => "1.0.0";
	public IReadOnlyList<IActionDefinition> Actions { get; }
	public bool IsInitialized { get; private set; }
	public IReadOnlyList<VariableDefinition> Variables { get; }

	internal Task? CurrentCycle
	{
		get
		{
			lock (_lock)
			{
				return _cycle;
			}
		}
	}

	// Sonar's client, address and mode as the last poll left them; null while Sonar is not answering.
	private SonarTarget? CurrentTarget()
	{
		lock (_lock)
		{
			return _client is { } client && _web is { } web ? new SonarTarget(client, web, _mode) : null;
		}
	}

	private ILogger Logger => _logger ?? IntegrationLog.For<LunaticSonarIntegration>(IntegrationId);

	public Task InitializeAsync(IIntegrationContext context)
	{
		IsInitialized = true;
		// The first read runs in the background: nothing here may hold up the host starting.
		return StartAsync(context.Variables);
	}

	public async Task ShutdownAsync()
	{
		await StopAsync().ConfigureAwait(false);
		IsInitialized = false;
	}

	internal Task StartAsync(IVariableApi? variables)
	{
		var coreProps = _readCoreProps();
		if (coreProps is null)
		{
			Logger.Debug("SteelSeries GG is not installed; Sonar stays off");
			return Task.CompletedTask;
		}

		lock (_lock)
		{
			if (_timer is not null)
			{
				return Task.CompletedTask;
			}

			_api = variables;
			_stop = new CancellationTokenSource();
			_client = new SonarClient(_ggHandler(), _webHandler());
			_writer = new SonarWriteCoalescer(SendWriteAsync, _time, WriteInterval);
			_timer = _time.CreateTimer(_ => RunCycle(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
		}

		RunCycle();
		return Task.CompletedTask;
	}

	internal async Task StopAsync()
	{
		Task? cycle;
		SonarClient? client;
		SonarWriteCoalescer? writer;
		CancellationTokenSource? stop;
		lock (_lock)
		{
			_timer?.Dispose();
			_timer = null;
			cycle = _cycle;
			client = _client;
			writer = _writer;
			stop = _stop;
			_client = null;
			_writer = null;
			_stop = null;
			_api = null;
			_web = null;
			_mode = null;
			_failures = 0;
		}

		stop?.Cancel();
		writer?.Dispose();
		if (cycle is not null)
		{
			await cycle.ConfigureAwait(false);
		}

		client?.Dispose();
		stop?.Dispose();
	}

	internal Task WhenWritesIdleAsync()
	{
		SonarWriteCoalescer? writer;
		lock (_lock)
		{
			writer = _writer;
		}

		return writer?.WhenIdleAsync() ?? Task.CompletedTask;
	}

	public ValueTask<VariableReading> ReadAsync(string localId, CancellationToken cancellationToken = default)
	{
		if (!SonarChannels.TryParseVariableId(localId, out var channel))
		{
			return ValueTask.FromResult(VariableReading.Unavailable);
		}

		lock (_lock)
		{
			return ValueTask.FromResult(_values.TryGetValue(channel, out var percent)
				? VariableReading.Of(percent, SonarPercent.Min, SonarPercent.Max, 1)
				: VariableReading.Unavailable);
		}
	}

	public ValueTask<VariableWriteResult> SetValueAsync(
		string localId,
		object? value,
		CancellationToken cancellationToken = default)
	{
		if (!SonarChannels.TryParseVariableId(localId, out var channel))
		{
			return ValueTask.FromResult(VariableWriteResult.NotFound());
		}

		if (!SonarPercent.TryRead(value, out var percent))
		{
			return ValueTask.FromResult(VariableWriteResult.InvalidValue());
		}

		SonarWriteCoalescer? writer;
		lock (_lock)
		{
			if (_mode == SonarMode.Stream)
			{
				WarnStreamOnceLocked();
				return ValueTask.FromResult(VariableWriteResult.Unavailable());
			}

			if (_web is null || _mode != SonarMode.Classic || _writer is null)
			{
				return ValueTask.FromResult(VariableWriteResult.Unavailable());
			}

			writer = _writer;
			_values[channel] = percent;
		}

		writer.Submit(channel, SonarPercent.ToLevel(percent));
		return ValueTask.FromResult(VariableWriteResult.Applied());
	}

	public void Dispose()
	{
		StopAsync().GetAwaiter().GetResult();
	}

	private static VariableDefinition Definition(SonarChannel channel)
	{
		return VariableDefinition.Eager(SonarChannels.VariableName(channel), VariableType.Numeric, 0,
				HostRefreshInterval)
			with
			{
				DisplayName = channel switch
				{
					SonarChannel.Master => AppStrings.Integrations.LunaticSonar.Variables.MasterVolume(),
					SonarChannel.Media => AppStrings.Integrations.LunaticSonar.Variables.MediaVolume(),
					SonarChannel.Chat => AppStrings.Integrations.LunaticSonar.Variables.ChatVolume(),
					_ => AppStrings.Integrations.LunaticSonar.Variables.AuxVolume()
				},
				Description = AppStrings.Integrations.LunaticSonar.Variables.VolumeDescription(),
				Unit = "%",
				SemanticKind = VariableSemanticKinds.Percentage,
				Write = new VariableWriteCapability()
			};
	}

	private static string? ReadCoreProps()
	{
		var path = Path.Combine(
			Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
			"SteelSeries", "SteelSeries Engine 3", "coreProps.json");
		try
		{
			return File.Exists(path) ? File.ReadAllText(path) : null;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}

	private void RunCycle()
	{
		lock (_lock)
		{
			if (_client is not { } client || _stop is not { } stop)
			{
				return;
			}

			_cycle = CycleAsync(client, stop.Token);
		}
	}

	private async Task CycleAsync(SonarClient client, CancellationToken token)
	{
		TimeSpan next;
		try
		{
			await PollAsync(client, token).ConfigureAwait(false);
			lock (_lock)
			{
				_failures = 0;
			}

			next = PollInterval;
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			return;
		}
		catch (Exception ex)
		{
			int failures;
			lock (_lock)
			{
				_web = null;
				_mode = null;
				failures = ++_failures;
			}

			if (failures == 1)
			{
				Logger.Debug(ex, "Sonar did not answer; looking for it again with backoff");
			}

			next = SonarBackoff.Delay(failures);
		}

		lock (_lock)
		{
			if (!token.IsCancellationRequested)
			{
				_timer?.Change(next, Timeout.InfiniteTimeSpan);
			}
		}
	}

	private async Task PollAsync(SonarClient client, CancellationToken token)
	{
		Uri? web;
		lock (_lock)
		{
			web = _web;
		}

		if (web is null)
		{
			var coreProps = _readCoreProps()
				?? throw new InvalidOperationException("coreProps.json is gone.");
			web = await client.DiscoverAsync(coreProps, token).ConfigureAwait(false)
				?? throw new InvalidOperationException("Sonar is not running on a loopback address.");
			lock (_lock)
			{
				_web = web;
			}
		}

		var mode = await client.GetModeAsync(web, token).ConfigureAwait(false)
			?? throw new InvalidOperationException("Sonar answered an unknown mode.");

		lock (_lock)
		{
			_mode = mode;
			if (mode == SonarMode.Stream)
			{
				WarnStreamOnceLocked();
				return;
			}

			_streamWarned = false;
		}

		var volumes = await client.GetClassicVolumesAsync(web, token).ConfigureAwait(false)
			?? throw new InvalidOperationException("Sonar answered unreadable volumes.");
		await PublishAsync(volumes, token).ConfigureAwait(false);
	}

	private async Task PublishAsync(SonarVolumes volumes, CancellationToken token)
	{
		List<string> changed = [];
		IVariableApi? api;
		lock (_lock)
		{
			api = _api;
			foreach (var channel in SonarChannels.All)
			{
				if (volumes.For(channel) is not { } level)
				{
					continue;
				}

				var percent = SonarPercent.ToPercent(level);
				if (_values.TryGetValue(channel, out var previous) && previous == percent)
				{
					continue;
				}

				_values[channel] = percent;
				changed.Add(SonarChannels.VariableId(channel));
			}
		}

		if (changed.Count > 0 && api is not null)
		{
			await api.RequestDefinitionRefreshAsync(changed, token).ConfigureAwait(false);
		}
	}

	private async Task SendWriteAsync(SonarChannel channel, double level, CancellationToken token)
	{
		Uri? web;
		SonarClient? client;
		lock (_lock)
		{
			web = _web;
			client = _client;
			if (_mode != SonarMode.Classic)
			{
				return;
			}
		}

		if (web is null || client is null)
		{
			return;
		}

		try
		{
			await client.SetVolumeAsync(web, channel, level, token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
		}
		catch (Exception ex)
		{
			Logger.Debug(ex, "Sonar did not take the {Channel} volume", channel);
		}
	}

	private void WarnStreamOnceLocked()
	{
		if (_streamWarned)
		{
			return;
		}

		_streamWarned = true;
		Logger.Warning("Sonar is in stream mode; its volumes are left as they are until it is back in classic mode");
	}
}
