using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MacroDeck.Localization;
using MacroDeck.Sdk.Actions;
using MacroDeckHost.Integrations.LunaticSonar.Models;
using MacroDeckHost.Integrations.LunaticSonar.Protocol;
using MacroDeckHost.Localization;
using Serilog;
using Strings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticSonar;

namespace MacroDeckHost.Integrations.LunaticSonar.Actions;

// Sends one Sonar channel to the next output device on each tap (classic mode only). The devices it rotates
// through are the ones the user checks, in the order Sonar lists them; with none checked it uses every one.
// The button shows one state per device and follows the device the channel really plays on.
internal sealed class CycleOutputActionDefinition : IDynamicOptionsActionDefinition, IStateProviderActionDefinition
{
	public const string ChannelParameter = "channel";
	public const string DevicesParameter = "devices";

	private const int SlugLength = 40;

	// The included icon pack's id and the way it names its icons (IncludedIconPack in the host application layer).
	// Integrations may only use the public SDK, so the calculation is repeated here and a unit test holds the two
	// together.
	private const string IncludedPackId = "0199b6f27c1e7a3d9e515f0c2a8d4b61";
	private const string GenericIcon = "volume-2";

	// First match wins, so "Bluetooth Headphones" is headphones and "TV (HDMI)" is a monitor. Names are matched
	// without accents and in lowercase.
	private static readonly (Regex Pattern, string Icon)[] _iconRules =
	[
		(Rule(@"headset"), "headset"),
		(Rule(@"headphone|auricular|\bcascos?\b"), "headphones"),
		(Rule(@"speaker|parlante|altavo|bocina|soundbar|barra de sonido"), "speaker"),
		(Rule(@"monitor|display|hdmi"), "monitor"),
		(Rule(@"\btv\b|televisor|television"), "tv"),
		(Rule(@"\bmic\b|microphone|microfono"), "mic"),
		(Rule(@"bluetooth"), "bluetooth"),
		(Rule(@"\busb\b"), "usb")
	];

	private static readonly IReadOnlyList<ActionParameterOption> _channels =
	[
		new() { Value = "game", Label = Strings.Channels.Game() },
		new() { Value = "chat", Label = Strings.Channels.Chat() },
		new() { Value = "media", Label = Strings.Channels.Media() },
		new() { Value = "aux", Label = Strings.Channels.Aux() }
	];

	private readonly Func<SonarTarget?> _target;
	private readonly SonarOutputReader _reader;
	private readonly Func<ILogger> _logger;

	public CycleOutputActionDefinition(Func<SonarTarget?> target, SonarOutputReader reader, Func<ILogger> logger)
	{
		_target = target;
		_reader = reader;
		_logger = logger;
	}

	public string Id => "cycle-output";

	public LocalizedText Name => Strings.Actions.CycleOutput.Name();

	public LocalizedText Description => Strings.Actions.CycleOutput.Description();

	public IReadOnlyList<ActionParameter> Parameters { get; } =
	[
		ActionParameter.Choice(ChannelParameter,
			_channels,
			Strings.Actions.CycleOutput.ChannelLabel(),
			Strings.Actions.CycleOutput.ChannelDescription(),
			required: true),
		ActionParameter.MultiSelect(DevicesParameter,
			label: Strings.Actions.CycleOutput.DevicesLabel(),
			description: Strings.Actions.CycleOutput.DevicesDescription())
	];

	public IActionExecutor CreateExecutor()
	{
		return new Executor(_target, _reader, _logger);
	}

	public async Task<DynamicOptionsResult> GetDynamicOptionsAsync(
		DynamicOptionsContext context,
		CancellationToken cancellationToken)
	{
		if (context.ParameterName != DevicesParameter || _target() is not { } target)
		{
			return new DynamicOptionsResult { Options = [] };
		}

		try
		{
			var devices = await _reader.GetDevicesAsync(target, false, cancellationToken).ConfigureAwait(false);
			return new DynamicOptionsResult
			{
				Options = [.. devices.Select(device => new ActionParameterOption { Value = device.Id, Label = device.Name })],
				CacheSeconds = 5
			};
		}
		catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ObjectDisposedException)
		{
			_logger().Debug(ex, "Sonar did not list its output devices");
			return new DynamicOptionsResult { Options = [] };
		}
	}

	// One state per device the button cycles through, named after it, plus "unavailable" for when Sonar cannot
	// be read. A device that is unplugged keeps its state (and its last name) so the button keeps its look.
	// When the channel plays on a device that is not one of them, no state is active.
	public async Task<ActionStateSnapshot?> GetActionStateAsync(
		IReadOnlyDictionary<string, object?> parameters,
		CancellationToken cancellationToken)
	{
		var channel = parameters.GetValueOrDefault(ChannelParameter) as string;
		if (!SonarOutputChannels.IsKnown(channel))
		{
			return null;
		}

		var selected = ReadDevices(parameters.GetValueOrDefault(DevicesParameter));
		IReadOnlyList<SonarOutputDevice> devices = [];
		string? current = null;
		var readable = false;

		if (_target() is { Mode: SonarMode.Classic } target)
		{
			try
			{
				var listing = _reader.GetDevicesAsync(target, false, cancellationToken);
				var redirections = _reader.GetRedirectionsAsync(target, false, cancellationToken);
				devices = await listing.ConfigureAwait(false);
				current = (await redirections.ConfigureAwait(false)).GetValueOrDefault(channel!);
				readable = true;
			}
			catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
				ex is HttpRequestException or TaskCanceledException or ObjectDisposedException)
			{
				_logger().Debug(ex, "Sonar did not report the {Channel} output", channel);
			}
		}

		List<(string Id, LocalizedText Name, string? Plain)> shown = [];
		foreach (var device in devices.Where(d => selected.Count == 0 || selected.Contains(d.Id)))
		{
			shown.Add((device.Id, device.Name, device.Name));
		}

		foreach (var id in selected.Where(id => shown.All(s => s.Id != id)))
		{
			var remembered = _reader.NameOf(id);
			shown.Add((id, remembered ?? (LocalizedText)Strings.Actions.CycleOutput.UnknownDevice(), remembered));
		}

		if (shown.Count == 0)
		{
			return null;
		}

		// The icon only counts when a button first adopts the state, so a device keeps the icon the user picked.
		List<ActionStateDefinition> states =
		[
			.. shown.Select(s => WithIcon(new ActionStateDefinition(StateId(s.Id), s.Name), IconNameFor(s.Plain)))
		];
		states.Add(WithIcon(ActionStates.Unavailable, GenericIcon));

		var active = !readable
			? ActionStates.Unavailable.Id
			: current is not null && shown.Any(s => s.Id == current)
				? StateId(current)
				: null;
		return new ActionStateSnapshot(states, active);
	}

	// The icon a device's state starts with, by what its name says (Spanish or English). Anything else is the
	// generic audio icon.
	internal static string IconNameFor(string? deviceName)
	{
		if (string.IsNullOrWhiteSpace(deviceName))
		{
			return GenericIcon;
		}

		var plain = new StringBuilder();
		foreach (var c in deviceName.Normalize(NormalizationForm.FormD))
		{
			if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
			{
				plain.Append(char.ToLowerInvariant(c));
			}
		}

		var text = plain.ToString();
		foreach (var (pattern, icon) in _iconRules)
		{
			if (pattern.IsMatch(text))
			{
				return icon;
			}
		}

		return GenericIcon;
	}

	// The id of an included icon, which is how a state's default appearance names it. Name-based, like the pack.
	internal static string IconIdFor(string iconName)
	{
		var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{IncludedPackId}/{iconName}"));
		var bytes = hash.AsSpan(0, 16).ToArray();
		bytes[6] = (byte)(bytes[6] & 0x0F | 0x50);
		bytes[8] = (byte)(bytes[8] & 0x3F | 0x80);
		return new Guid(bytes, true).ToString();
	}

	private static Regex Rule(string pattern)
	{
		return new Regex(pattern, RegexOptions.CultureInvariant | RegexOptions.Compiled);
	}

	private static ActionStateDefinition WithIcon(ActionStateDefinition state, string iconName)
	{
		return state with
		{
			DefaultAppearance = (state.DefaultAppearance ?? new ActionStateAppearance()) with { IconId = IconIdFor(iconName) }
		};
	}

	// Lowercase kebab-case, derived only from the device id: the same device keeps the same state id whatever
	// else is checked or in whatever order, and the hash keeps two ids that slug alike apart.
	internal static string StateId(string deviceId)
	{
		StringBuilder slug = new();
		foreach (var c in deviceId.ToLowerInvariant())
		{
			if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
			{
				slug.Append(c);
			}
			else if (slug.Length > 0 && slug[^1] != '-')
			{
				slug.Append('-');
			}
		}

		var text = slug.ToString().Trim('-');
		text = text.Length > SlugLength ? text[^SlugLength..].Trim('-') : text;
		var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(deviceId)))[..8].ToLowerInvariant();
		return text.Length == 0 ? "d-" + hash : "d-" + text + "-" + hash;
	}

	// The checkboxes the user ticked, without repeats. Nothing ticked is an empty list.
	internal static IReadOnlyList<string> ReadDevices(object? raw)
	{
		IEnumerable<string?> items = raw switch
		{
			null => [],
			string text when text.TrimStart().StartsWith('[') => FromJson(text),
			string text => [text],
			JsonElement { ValueKind: JsonValueKind.Array } element => element.EnumerateArray().Select(ReadText),
			JsonElement element => [ReadText(element)],
			IEnumerable<string> values => values,
			IEnumerable<object?> values => values.Select(v => v is JsonElement e ? ReadText(e) : v?.ToString()),
			_ => []
		};

		return [.. items.Select(i => i?.Trim()).Where(i => !string.IsNullOrEmpty(i)).Select(i => i!).Distinct(StringComparer.Ordinal)];
	}

	// The device after the current one, going back to the first after the last. A current device that is not in
	// the list goes to the first.
	internal static string Next(IReadOnlyList<string> usable, string? current)
	{
		var index = current is null ? -1 : usable.ToList().IndexOf(current);
		return usable[(index + 1) % usable.Count];
	}

	private static List<string?> FromJson(string text)
	{
		try
		{
			using var document = JsonDocument.Parse(text);
			return document.RootElement.ValueKind == JsonValueKind.Array
				? [.. document.RootElement.EnumerateArray().Select(ReadText)]
				: [];
		}
		catch (JsonException)
		{
			return [];
		}
	}

	private static string? ReadText(JsonElement element)
	{
		return element.ValueKind == JsonValueKind.String ? element.GetString() : null;
	}

	private sealed class Executor : IActionExecutor
	{
		private readonly Func<SonarTarget?> _target;
		private readonly SonarOutputReader _reader;
		private readonly Func<ILogger> _logger;

		public Executor(Func<SonarTarget?> target, SonarOutputReader reader, Func<ILogger> logger)
		{
			_target = target;
			_reader = reader;
			_logger = logger;
		}

		public async Task<ActionResult> ExecuteAsync(ActionExecutionContext context)
		{
			var channel = context.Parameters.GetValueOrDefault(ChannelParameter) as string;
			if (!SonarOutputChannels.IsKnown(channel))
			{
				return ActionResult.Failed(ActionErrorCodes.InvalidParameter, Strings.Errors.NoChannel());
			}

			if (_target() is not { Mode: not null } target)
			{
				return ActionResult.Failed(ActionErrorCodes.NotConnected, Strings.Errors.NotRunning());
			}

			if (target.Mode == SonarMode.Stream)
			{
				return ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.StreamMode());
			}

			var selected = ReadDevices(context.Parameters.GetValueOrDefault(DevicesParameter));
			try
			{
				// Both reads are fresh: the choice depends on what is plugged in and playing right now.
				var devices = await _reader.GetDevicesAsync(target, true, context.CancellationToken).ConfigureAwait(false);
				var usable = devices
					.Where(d => selected.Count == 0 || selected.Contains(d.Id))
					.Select(d => d.Id)
					.ToList();
				if (usable.Count < 2)
				{
					return ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.NotEnoughDevices());
				}

				var redirections = await _reader.GetRedirectionsAsync(target, true, context.CancellationToken)
					.ConfigureAwait(false);
				var next = Next(usable, redirections.GetValueOrDefault(channel!));

				await target.Client.SetOutputDeviceAsync(target.Web, channel!, next, context.CancellationToken)
					.ConfigureAwait(false);
				_reader.ForgetRedirections();
				return ActionResult.Success();
			}
			catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or ObjectDisposedException)
			{
				_logger().Warning(ex, "Sonar did not take the {Channel} output change", channel);
				return ActionResult.Failed(ActionErrorCodes.ProviderError, Strings.Errors.NotTaken());
			}
		}
	}
}
