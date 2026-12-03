using MacroDeck.Localization;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.ConfigFlow;
using MacroDeck.Sdk.Logging;
using MacroDeck.Sdk.Ui;
using MacroDeck.Sdk.Variables;
using MacroDeck.Sdk.Widgets;
using MacroDeckHost.Integrations.LunaticAssist.Actions;
using MacroDeckHost.Integrations.LunaticAssist.Configuration;
using MacroDeckHost.Integrations.LunaticAssist.Models;
using MacroDeckHost.Integrations.LunaticAssist.Protocol;
using MacroDeckHost.Integrations.LunaticAssist.Variables;
using MacroDeckHost.Integrations.LunaticAssist.Widgets;
using MacroDeckHost.Localization;
using Serilog;

namespace MacroDeckHost.Integrations.LunaticAssist;

// Follows the Lunatic Assist server through its event stream and re-reads GET /api/deck on connect and on
// every "deck" event. Nothing polls while the stream is alive. When the server does not answer or the stream
// drops, the state turns Off and it tries again after 5, 10, 20 and 40 seconds, then once a minute.
[MacroDeckIntegration]
public sealed class LunaticAssistIntegration
	: IIntegration, IVariableProvider, IConfigFlowProvider, IWidgetTypeProvider, IUiProvider, IAssistDeckSource,
		IDisposable
{
	public const string IntegrationId = "app.codebypittana.lunatic-assist";

	private const string DeckEvent = "deck";

	private readonly Func<HttpMessageHandler> _handler;
	private readonly TimeProvider _time;
	private readonly ILogger? _logger;
	private readonly Lock _lock = new();
	private readonly AssistUiProvider _ui;

	private IIntegrationContext? _context;
	private AssistClient? _client;
	private CancellationTokenSource? _stop;
	private IVariableApi? _api;
	private Task? _loop;
	private AssistDeck _current = AssistDeck.Off;
	private EventHandler? _changed;

	public LunaticAssistIntegration()
		: this(AssistHttpHandlers.Create, TimeProvider.System)
	{
	}

	internal LunaticAssistIntegration(Func<HttpMessageHandler> handler, TimeProvider time, ILogger? logger = null)
	{
		_handler = handler;
		_time = time;
		_logger = logger;
		Variables = AssistVariables.Definitions();
		Actions = [new AssistReplyAction(this)];
		_ui = new AssistUiProvider(this, () => _context?.UiResources);
	}

	public IReadOnlyList<UiSurfaceDeclaration> Surfaces => _ui.Surfaces;

	event EventHandler? IAssistDeckSource.Changed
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

	public Task InitializeAsync(IWidgetTypeProviderContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		return context.RegisterWidgetTypeAsync(AssistWidgetType.Descriptor(), cancellationToken);
	}

	public IReadOnlyList<WidgetTypeDescriptor> GetWidgetTypes()
	{
		return [AssistWidgetType.Descriptor()];
	}

	public Task<IUiSession?> CreateSessionAsync(UiSessionRequest request, CancellationToken cancellationToken)
	{
		return _ui.CreateSessionAsync(request, cancellationToken);
	}

	public string Id => IntegrationId;
	public LocalizedText Name => AppStrings.Integrations.LunaticAssist.Name();
	public string Version => "1.0.0";
	public IReadOnlyList<IActionDefinition> Actions { get; }
	public bool IsInitialized { get; private set; }
	public IReadOnlyList<VariableDefinition> Variables { get; }

	public bool AllowsMultipleConfigurations => false;

	// The default address works without any setup.
	public bool RequiresConfiguration => false;

	internal AssistDeck Current
	{
		get
		{
			lock (_lock)
			{
				return _current;
			}
		}
	}

	private ILogger Logger => _logger ?? IntegrationLog.For<LunaticAssistIntegration>(IntegrationId);

	public IConfigFlow CreateConfigFlow()
	{
		return new AssistConfigFlow();
	}

	public async Task InitializeAsync(IIntegrationContext context)
	{
		IsInitialized = true;
		_context = context;
		var server = await ReadServerAsync(context.Config).ConfigureAwait(false);
		// The loop runs in the background: nothing here may hold up the host starting.
		await StartAsync(context.Variables, server).ConfigureAwait(false);
	}

	public async Task ShutdownAsync()
	{
		await StopAsync().ConfigureAwait(false);
		IsInitialized = false;
	}

	internal Task StartAsync(IVariableApi? variables, Uri server)
	{
		lock (_lock)
		{
			if (_loop is not null)
			{
				return Task.CompletedTask;
			}

			_api = variables;
			_stop = new CancellationTokenSource();
			_client = new AssistClient(_handler(), server);
			var client = _client;
			var token = _stop.Token;
			_loop = Task.Run(() => RunAsync(client, token), CancellationToken.None);
		}

		return Task.CompletedTask;
	}

	internal async Task StopAsync()
	{
		Task? loop;
		AssistClient? client;
		CancellationTokenSource? stop;
		EventHandler? changed;
		lock (_lock)
		{
			loop = _loop;
			client = _client;
			stop = _stop;
			_loop = null;
			_client = null;
			_stop = null;
			_api = null;
			changed = _current == AssistDeck.Off ? null : _changed;
			_current = AssistDeck.Off;
		}

		changed?.Invoke(this, EventArgs.Empty);

		stop?.Cancel();
		if (loop is not null)
		{
			await loop.ConfigureAwait(false);
		}

		client?.Dispose();
		stop?.Dispose();
	}

	public ValueTask<VariableReading> ReadAsync(string localId, CancellationToken cancellationToken = default)
	{
		return ValueTask.FromResult(AssistVariables.Read(Current, localId));
	}

	AssistDeck IAssistReplyTarget.Current => Current;

	async Task<AssistSendOutcome> IAssistReplyTarget.SendAsync(
		string conversationId,
		string text,
		CancellationToken cancellationToken)
	{
		AssistClient? client;
		lock (_lock)
		{
			client = _client;
		}

		if (client is null)
		{
			return AssistSendOutcome.Unreachable;
		}

		try
		{
			return await client.SendAsync(conversationId, text, cancellationToken).ConfigureAwait(false)
				? AssistSendOutcome.Sent
				: AssistSendOutcome.Refused;
		}
		catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
		{
			Logger.Debug(ex, "Lunatic Assist did not take the reply");
			return AssistSendOutcome.Unreachable;
		}
		catch (ObjectDisposedException)
		{
			return AssistSendOutcome.Unreachable;
		}
	}

	public void Dispose()
	{
		StopAsync().GetAwaiter().GetResult();
	}

	private static async Task<Uri> ReadServerAsync(IIntegrationConfig config)
	{
		try
		{
			var entries = await config.GetEntriesAsync().ConfigureAwait(false);
			if (entries.Count == 0)
			{
				return AssistEndpoint.Default;
			}

			return AssistEndpoint.Resolve(
				await config.GetStringAsync(entries[0].Id, AssistEndpoint.UrlKey).ConfigureAwait(false));
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			return AssistEndpoint.Default;
		}
	}

	private async Task RunAsync(AssistClient client, CancellationToken token)
	{
		var failures = 0;
		while (!token.IsCancellationRequested)
		{
			try
			{
				using var response = await client.OpenEventsAsync(token).ConfigureAwait(false);
				await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
				await PublishAsync(await client.GetDeckAsync(token).ConfigureAwait(false), token)
					.ConfigureAwait(false);
				failures = 0;

				await foreach (var name in AssistSse.ReadEventsAsync(stream, token).ConfigureAwait(false))
				{
					if (name == DeckEvent)
					{
						await PublishAsync(await client.GetDeckAsync(token).ConfigureAwait(false), token)
							.ConfigureAwait(false);
					}
				}

				Logger.Debug("The Lunatic Assist event stream ended; connecting again with backoff");
			}
			catch (OperationCanceledException) when (token.IsCancellationRequested)
			{
				return;
			}
			catch (Exception ex)
			{
				if (failures == 0)
				{
					Logger.Debug(ex, "Lunatic Assist did not answer; trying again with backoff");
				}
			}

			failures++;
			try
			{
				await PublishAsync(AssistDeck.Off, token).ConfigureAwait(false);
				await Task.Delay(AssistBackoff.Delay(failures), _time, token).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (token.IsCancellationRequested)
			{
				return;
			}
		}
	}

	private async Task PublishAsync(AssistDeck deck, CancellationToken token)
	{
		IReadOnlyList<string> changed;
		IVariableApi? api;
		EventHandler? widgets;
		lock (_lock)
		{
			if (token.IsCancellationRequested)
			{
				return;
			}

			changed = AssistVariables.Changed(_current, deck);
			// The widgets also draw the suggestions and the time, which no variable carries.
			widgets = ReferenceEquals(_current, deck) ? null : _changed;
			_current = deck;
			api = _api;
		}

		widgets?.Invoke(this, EventArgs.Empty);

		if (changed.Count > 0 && api is not null)
		{
			await api.RequestDefinitionRefreshAsync(changed, token).ConfigureAwait(false);
		}
	}
}
