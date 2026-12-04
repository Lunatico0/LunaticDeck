using System.Buffers;
using System.Globalization;
using MacroDeck.Ui.Model.Resources;
using MacroDeck.Ui.Runtime;
using MacroDeckHost.Application.Rendering;
using MacroDeckHost.Application.Ui.Resources;
using MacroDeckHost.Application.Ui.Sessions;
using MacroDeckHost.Application.Ui.Transport.Messages.Widgets;
using MacroDeckHost.Application.Variables;
using Microsoft.Extensions.DependencyInjection;
using ILogger = Serilog.ILogger;

namespace MacroDeckHost.Widgets.ActionButton;

/// <summary>The stored <c>displayMode</c> values of an Action Button whose <c>preset</c> is <c>display</c>.</summary>
internal static class ActionButtonDisplayModes
{
	public const string Text = "text";

	public const string Image = "image";

	public const string Value = "value";

	public const string Progress = "progress";

	/// <summary>An unknown or missing mode is <see cref="Text" />: today's behaviour, never an error.</summary>
	public static string Normalize(string? mode)
	{
		return mode switch
		{
			Image => Image,
			Value => Value,
			Progress => Progress,
			_ => Text
		};
	}
}

/// <summary>
/// What a Display button draws from its rendered <c>displayValue</c>: the text for the <c>value</c> and
/// <c>progress</c> modes and the local image for the <c>image</c> mode. The view only reads these two cells; the
/// session (or the provider, for the first frame) is what writes them, through <see cref="Update" />.
///
/// <para>
/// <b>Memory.</b> At most one image is held per instance: the bytes live once, in the resource store, under a
/// name unique to this instance, so a new path or a changed file replaces it in place and nothing accumulates.
/// It is removed when the path stops being a valid image, when the mode stops being <c>image</c>, and on
/// <see cref="Dispose" />. The host never decodes the image and never keeps a second copy of the bytes.
/// </para>
/// </summary>
internal sealed class ActionButtonDisplayState : IDisposable
{
	public const int MaxImageBytes = 5 * 1024 * 1024;

	private const string ResourceOwnerId = "app.macro-deck.widget-action-button-display";

	private static readonly Dictionary<string, string> _mediaTypeByExtension = new(StringComparer.OrdinalIgnoreCase)
	{
		[".png"] = "image/png",
		[".jpg"] = "image/jpeg",
		[".jpeg"] = "image/jpeg",
		[".gif"] = "image/gif",
		[".webp"] = "image/webp",
		[".bmp"] = "image/bmp",
		[".svg"] = "image/svg+xml"
	};

	private static readonly SearchValues<char> _schemeCharacters
		= SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789+-.");

	private readonly IUiResourceStore _store;
	private readonly Func<string, byte[]> _readFile;
	private readonly string _resourceName = "display-" + Guid.NewGuid().ToString("N");
	private readonly Lock _sync = new();

	private string? _cachedPath;
	private DateTime _cachedWriteUtc;
	private long _cachedLength;
	private UiResource? _cached;
	private bool _disposed;

	public ActionButtonDisplayState(IUiResourceStore store, Func<string, byte[]>? readFile = null)
	{
		ArgumentNullException.ThrowIfNull(store);

		_store = store;
		_readFile = readFile ?? File.ReadAllBytes;
	}

	/// <summary>The rendered value, set only while the mode is <c>value</c> or <c>progress</c>.</summary>
	public UiState<string?> Text { get; } = new(null);

	/// <summary>The image resource, set only while the mode is <c>image</c> and the path is a valid file.</summary>
	public UiState<UiResource?> Image { get; } = new(null);

	/// <summary>Resolves and applies in one step. The session splits the two so the file read stays outside
	/// its view lock.</summary>
	public void Update(ActionButtonWidgetData config, string? rendered)
	{
		ArgumentNullException.ThrowIfNull(config);

		Apply(config, rendered, ResolveImage(config, rendered));
	}

	/// <summary>The image for <paramref name="rendered" /> when the mode is <c>image</c>, else null and the
	/// held image released. Does the file IO, so call it outside any lock that guards a view.</summary>
	public UiResource? ResolveImage(ActionButtonWidgetData config, string? rendered)
	{
		ArgumentNullException.ThrowIfNull(config);

		return config.DisplayMode == ActionButtonDisplayModes.Image ? Resolve(rendered) : Release();
	}

	/// <summary>Writes the two cells. Cheap; no IO. Call inside the view's batch.</summary>
	public void Apply(ActionButtonWidgetData config, string? rendered, UiResource? image)
	{
		ArgumentNullException.ThrowIfNull(config);

		var mode = config.DisplayMode;
		var showsImage = mode == ActionButtonDisplayModes.Image && image is not null;

		Text.Value = mode is ActionButtonDisplayModes.Value or ActionButtonDisplayModes.Progress ? rendered : null;
		Image.Value = showsImage ? image : null;

		if (!showsImage && image is not null)
		{
			// The config left image mode while this image was being read.
			Release();
		}
	}

	/// <summary>The percentage a <c>progress</c> value means: 0 to 100, invariant culture, an optional trailing
	/// percent sign, clamped. Anything that is not a finite number is 0.</summary>
	public static double ParsePercent(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return 0;
		}

		var text = value.Trim();

		if (text.EndsWith('%'))
		{
			text = text[..^1].TrimEnd();
		}

		if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
			|| !double.IsFinite(number))
		{
			return 0;
		}

		return Math.Clamp(number, 0, 100);
	}

	public void Dispose()
	{
		lock (_sync)
		{
			_disposed = true;
		}

		Release();
	}

	private UiResource? Resolve(string? value)
	{
		if (!TryFile(value, out var path, out var mediaType, out var info))
		{
			return Release();
		}

		lock (_sync)
		{
			if (_cached is not null
				&& string.Equals(_cachedPath, path, StringComparison.Ordinal)
				&& _cachedWriteUtc == info.LastWriteTimeUtc
				&& _cachedLength == info.Length)
			{
				return _cached;
			}
		}

		byte[] bytes;

		try
		{
			bytes = _readFile(path);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return Release();
		}

		if (bytes.Length == 0 || bytes.Length > MaxImageBytes)
		{
			return Release();
		}

		lock (_sync)
		{
			if (_disposed)
			{
				return null;
			}

			_cached = _store.Register(new UiResourceRegistration
			{
				OwnerId = ResourceOwnerId,
				Name = _resourceName,
				MediaType = mediaType,
				Content = bytes,
				MaxBytes = MaxImageBytes
			});
			_cachedPath = path;
			_cachedWriteUtc = info.LastWriteTimeUtc;
			_cachedLength = info.Length;

			return _cached;
		}
	}

	private UiResource? Release()
	{
		lock (_sync)
		{
			if (_cached is not null)
			{
				_store.Remove(_cached.ResourceId);
			}

			_cached = null;
			_cachedPath = null;
		}

		return null;
	}

	/// <summary>A local, allowed, non-empty, not oversized file. Never a URL: a value with a scheme, a UNC path
	/// (which would make the host open a network share) and anything unreadable are all just "no image".</summary>
	private static bool TryFile(string? value, out string path, out string mediaType, out FileInfo info)
	{
		path = string.Empty;
		mediaType = string.Empty;
		info = null!;

		if (string.IsNullOrWhiteSpace(value))
		{
			return false;
		}

		var candidate = value.Trim();

		if (HasUriScheme(candidate) || candidate.StartsWith(@"\\", StringComparison.Ordinal)
			|| candidate.StartsWith("//", StringComparison.Ordinal))
		{
			return false;
		}

		try
		{
			var full = Path.GetFullPath(candidate);

			if (!_mediaTypeByExtension.TryGetValue(Path.GetExtension(full), out var type))
			{
				return false;
			}

			var file = new FileInfo(full);

			if (!file.Exists || file.Length == 0 || file.Length > MaxImageBytes)
			{
				return false;
			}

			path = full;
			mediaType = type;
			info = file;

			return true;
		}
		catch (Exception exception) when (exception is IOException
			or UnauthorizedAccessException
			or ArgumentException
			or NotSupportedException)
		{
			return false;
		}
	}

	// "C:\x" is a drive; "http:", "file:", "data:" and the rest are schemes (two or more characters).
	private static bool HasUriScheme(string value)
	{
		var colon = value.IndexOf(':');

		if (colon < 2)
		{
			return false;
		}

		return value.AsSpan(0, colon).IndexOfAnyExcept(_schemeCharacters) < 0;
	}
}

/// <summary>
/// Keeps an <see cref="ActionButtonDisplayState" /> in step with its rendered <c>displayValue</c>, the way the
/// session keeps its labels in step: it renders the template through <see cref="ILabelTextService.ResolvePreview" />
/// (the same renderer and Widget variable scope the labels use) and re-renders whenever a variable changes.
/// Only a template that actually contains Liquid subscribes, and only while the mode uses the value, so a plain
/// button costs nothing.
///
/// <para>
/// Rendering and file reading run outside the session's view lock; only the cheap cell writes run inside it,
/// through <c>applyLocked</c>. A burst of variable changes coalesces into one trailing render.
/// </para>
/// </summary>
internal sealed class ActionButtonDisplayDriver : IAsyncDisposable
{
	private readonly ActionButtonDisplayState _state;
	private readonly IWidgetRenderSignals _signals;
	private readonly IServiceScopeFactory _scopes;
	private readonly Func<ActionButtonWidgetData> _config;
	private readonly string? _scopeId;
	private readonly Action<Action> _applyLocked;
	private readonly Lock _sync = new();
	private readonly CancellationTokenSource _lifetime = new();
	private readonly TimeProvider? _timeProvider;
	private readonly IUiSessionVisibility? _visibility;
	private readonly ILogger? _logger;

	private IDisposable? _subscription;
	private ActionButtonScriptLoop? _scriptLoop;
	private string? _hostSessionId;
	private string? _scriptOutput;
	private bool _running;
	private bool _dirty;
	private bool _disposed;
	private Task? _task;

	public ActionButtonDisplayDriver(
		ActionButtonDisplayState state,
		IWidgetRenderSignals signals,
		IServiceScopeFactory scopes,
		Func<ActionButtonWidgetData> config,
		string? scopeId,
		Action<Action> applyLocked,
		TimeProvider? timeProvider = null,
		IUiSessionVisibility? visibility = null,
		ILogger? logger = null)
	{
		ArgumentNullException.ThrowIfNull(state);
		ArgumentNullException.ThrowIfNull(signals);
		ArgumentNullException.ThrowIfNull(scopes);
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(applyLocked);

		_state = state;
		_signals = signals;
		_scopes = scopes;
		_config = config;
		_scopeId = scopeId;
		_applyLocked = applyLocked;
		_timeProvider = timeProvider;
		_visibility = visibility;
		_logger = logger;
	}

	/// <summary>Re-reads the config: subscribes or unsubscribes as the template needs, clears the cells when the
	/// value is no longer used, and applies a literal value directly. <paramref name="render" /> asks for a render
	/// of a Liquid template now; false trusts the value the provider already seeded.</summary>
	public void Sync(bool render)
	{
		var config = _config();
		var liquid = config.UsesDisplayValue && VariableTemplateRenderer.ContainsLiquid(config.DisplayValue);
		var script = config.UsesDisplayValue && config.DisplayScriptId is not null;
		var live = liquid || script;

		lock (_sync)
		{
			if (_disposed)
			{
				return;
			}

			if (liquid && _subscription is null)
			{
				_subscription = _signals.SubscribeVariableChanged(Schedule);
			}
			else if (!liquid && _subscription is not null)
			{
				_subscription.Dispose();
				_subscription = null;
			}
		}

		var restarted = SyncScript(config);

		if (live)
		{
			if (render || restarted)
			{
				Schedule();
			}

			return;
		}

		var literal = config.UsesDisplayValue ? config.DisplayValue : null;
		var image = _state.ResolveImage(config, literal);

		_applyLocked(() => _state.Apply(_config(), literal, image));
	}

	/// <summary>Hands over the id of the UI session this driver is served under: a script source runs only once
	/// it is known.</summary>
	public void BindHostSession(string sessionId)
	{
		ArgumentException.ThrowIfNullOrEmpty(sessionId);

		lock (_sync)
		{
			if (_disposed)
			{
				return;
			}

			_hostSessionId = sessionId;
		}

		if (SyncScript(_config()))
		{
			Schedule();
		}
	}

	/// <summary>Starts, restarts or stops the script loop to match <paramref name="config" />. Never called under
	/// <see cref="_sync" />: the loop delivers its output under its own gate and then takes ours. Returns true when
	/// the loop (re)started, so the old output was dropped and the cells should render again.</summary>
	private bool SyncScript(ActionButtonWidgetData config)
	{
		var scriptId = config.UsesDisplayValue ? config.DisplayScriptId : null;
		ActionButtonScriptLoop? loop;
		string? sessionId;

		lock (_sync)
		{
			if (_disposed)
			{
				return false;
			}

			sessionId = _hostSessionId;

			if (scriptId is null || sessionId is null || _visibility is null)
			{
				loop = _scriptLoop;
				_scriptLoop = null;
				_scriptOutput = null;
			}
			else
			{
				loop = _scriptLoop ??= new ActionButtonScriptLoop(_scopes,
					_timeProvider ?? TimeProvider.System,
					_visibility,
					OnScriptOutput,
					_logger,
					// The loop only exists on a real key, where the scope id is the widget's own id.
					_scopeId);
			}
		}

		if (scriptId is null || sessionId is null || _visibility is null)
		{
			if (loop is not null)
			{
				loop.Stop();
				_ = loop.DisposeAsync().AsTask();
			}

			return false;
		}

		if (!loop!.Start(sessionId, scriptId.Value, config.DisplayScriptInterval))
		{
			return false;
		}

		lock (_sync)
		{
			_scriptOutput = null;
		}

		return true;
	}

	private void OnScriptOutput(string? output)
	{
		lock (_sync)
		{
			if (_disposed)
			{
				return;
			}

			_scriptOutput = output;
		}

		Schedule();
	}

	public async ValueTask DisposeAsync()
	{
		Task? task;
		ActionButtonScriptLoop? loop;

		lock (_sync)
		{
			_disposed = true;
			_subscription?.Dispose();
			_subscription = null;
			loop = _scriptLoop;
			_scriptLoop = null;
			task = _task;
		}

		if (loop is not null)
		{
			await loop.DisposeAsync().ConfigureAwait(false);
		}

		await _lifetime.CancelAsync().ConfigureAwait(false);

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

		_lifetime.Dispose();
		_state.Dispose();
	}

	private void Schedule()
	{
		lock (_sync)
		{
			if (_disposed)
			{
				return;
			}

			_dirty = true;

			if (_running)
			{
				return;
			}

			_running = true;
			_task = Task.Run(() => RunAsync(_lifetime.Token), CancellationToken.None);
		}
	}

	private async Task RunAsync(CancellationToken cancellationToken)
	{
		try
		{
			while (true)
			{
				lock (_sync)
				{
					_dirty = false;
				}

				await RenderOnceAsync(cancellationToken).ConfigureAwait(false);

				lock (_sync)
				{
					if (!_dirty)
					{
						_running = false;

						return;
					}
				}
			}
		}
		catch (OperationCanceledException)
		{
		}
		finally
		{
			lock (_sync)
			{
				_running = false;
			}
		}
	}

	private async Task RenderOnceAsync(CancellationToken cancellationToken)
	{
		var config = _config();

		if (!config.UsesDisplayValue)
		{
			return;
		}

		string? rendered;
		string? output;

		lock (_sync)
		{
			output = _scriptOutput;
		}

		var request = new LabelImagePreviewRequest { Label = config.DisplayValue, ScopeRefId = _scopeId };

		if (config.DisplayScriptId is not null && string.IsNullOrWhiteSpace(output)
		    && !string.IsNullOrWhiteSpace(config.EmptyText))
		{
			// No output yet, an empty one or a failed run: the Display shows its empty text.
			rendered = config.EmptyText;
		}
		else
		{
			await using var scope = _scopes.CreateAsyncScope();
			var labelTextService = scope.ServiceProvider.GetRequiredService<ILabelTextService>();

			rendered = config.DisplayScriptId is not null
				? await labelTextService.ResolveScriptPreview(request, output, cancellationToken).ConfigureAwait(false)
				: await labelTextService.ResolvePreview(request, cancellationToken).ConfigureAwait(false);
		}

		cancellationToken.ThrowIfCancellationRequested();

		var image = _state.ResolveImage(config, rendered);

		cancellationToken.ThrowIfCancellationRequested();

		_applyLocked(() =>
		{
			var current = _config();

			// A config that stopped using the value while this rendered clears the cells and drops the image.
			_state.Apply(current, current.UsesDisplayValue ? rendered : null, image);
		});
	}
}
