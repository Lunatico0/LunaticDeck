using MacroDeck.Localization;
using MacroDeck.Sdk.Actions;
using MacroDeckHost.Integrations.LunaticSonar.Models;
using MacroDeckHost.Integrations.LunaticSonar.Protocol;
using MacroDeckHost.Localization;
using Serilog;
using Strings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticSonar;

namespace MacroDeckHost.Integrations.LunaticSonar.Actions;

// What the action needs from the integration: Sonar's client, its loopback address and its mode, or null
// while Sonar is not answering.
internal sealed record SonarTarget(SonarClient Client, Uri Web, SonarMode? Mode);

// Sends one Sonar channel to a physical output device (classic mode only).
internal sealed class SetOutputActionDefinition : IDynamicOptionsActionDefinition
{
	public const string ChannelParameter = "channel";
	public const string DeviceParameter = "device";

	private static readonly IReadOnlyList<ActionParameterOption> _channels =
	[
		new() { Value = "game", Label = Strings.Channels.Game() },
		new() { Value = "chat", Label = Strings.Channels.Chat() },
		new() { Value = "media", Label = Strings.Channels.Media() },
		new() { Value = "aux", Label = Strings.Channels.Aux() }
	];

	private readonly Func<SonarTarget?> _target;
	private readonly Func<ILogger> _logger;

	public SetOutputActionDefinition(Func<SonarTarget?> target, Func<ILogger> logger)
	{
		_target = target;
		_logger = logger;
	}

	public string Id => "set-output";

	public LocalizedText Name => Strings.Actions.SetOutput.Name();

	public LocalizedText Description => Strings.Actions.SetOutput.Description();

	public IReadOnlyList<ActionParameter> Parameters { get; } =
	[
		ActionParameter.Choice(ChannelParameter,
			_channels,
			Strings.Actions.SetOutput.ChannelLabel(),
			Strings.Actions.SetOutput.ChannelDescription(),
			required: true),
		ActionParameter.DynamicChoice(DeviceParameter,
			Strings.Actions.SetOutput.DeviceLabel(),
			Strings.Actions.SetOutput.DeviceDescription(),
			placeholder: Strings.Actions.SetOutput.DevicePlaceholder(),
			required: true)
	];

	public IActionExecutor CreateExecutor()
	{
		return new Executor(_target, _logger);
	}

	public async Task<DynamicOptionsResult> GetDynamicOptionsAsync(
		DynamicOptionsContext context,
		CancellationToken cancellationToken)
	{
		if (context.ParameterName != DeviceParameter || _target() is not { } target)
		{
			return new DynamicOptionsResult { Options = [] };
		}

		try
		{
			var devices = await target.Client.GetOutputDevicesAsync(target.Web, cancellationToken)
				.ConfigureAwait(false);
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

	private sealed class Executor : IActionExecutor
	{
		private readonly Func<SonarTarget?> _target;
		private readonly Func<ILogger> _logger;

		public Executor(Func<SonarTarget?> target, Func<ILogger> logger)
		{
			_target = target;
			_logger = logger;
		}

		public async Task<ActionResult> ExecuteAsync(ActionExecutionContext context)
		{
			var channel = context.Parameters.GetValueOrDefault(ChannelParameter) as string;
			if (!SonarOutputChannels.IsKnown(channel))
			{
				return ActionResult.Failed(ActionErrorCodes.InvalidParameter, Strings.Errors.NoChannel());
			}

			if (context.Parameters.GetValueOrDefault(DeviceParameter) is not string { Length: > 0 } device)
			{
				return ActionResult.Failed(ActionErrorCodes.InvalidParameter, Strings.Errors.NoDevice());
			}

			if (_target() is not { Mode: not null } target)
			{
				return ActionResult.Failed(ActionErrorCodes.NotConnected, Strings.Errors.NotRunning());
			}

			if (target.Mode == SonarMode.Stream)
			{
				return ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.StreamMode());
			}

			try
			{
				await target.Client.SetOutputDeviceAsync(target.Web, channel!, device, context.CancellationToken)
					.ConfigureAwait(false);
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
