using MacroDeck.Localization;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.ConfigFlow;
using Strings = MacroDeckHost.Localization.AppStrings.Integrations.LunaticAssist.Config;

namespace MacroDeckHost.Integrations.LunaticAssist.Configuration;

// One step: the server address. Saving it makes the host initialize the integration again with it.
public sealed class AssistConfigFlow : IConfigFlow
{
	public const string StepId = "server";

	public Task<ConfigFlowResult> StartAsync(IConfigFlowContext context, CancellationToken cancellationToken)
	{
		return Task.FromResult(ConfigFlowResult.Step(Step()));
	}

	public Task<ConfigFlowResult> SubmitAsync(
		string stepId,
		IReadOnlyDictionary<string, object?> input,
		IConfigFlowContext context,
		CancellationToken cancellationToken)
	{
		if (stepId != StepId)
		{
			return Task.FromResult(ConfigFlowResult.Error(Step(), Strings.UnknownStep()));
		}

		if (!AssistEndpoint.TryParse(input.GetValueOrDefault(AssistEndpoint.UrlKey)?.ToString(), out var server))
		{
			return Task.FromResult(ConfigFlowResult.Error(Step(),
				fieldErrors: new Dictionary<string, LocalizedText>(StringComparer.Ordinal)
				{
					[AssistEndpoint.UrlKey] = Strings.InvalidUrl()
				}));
		}

		return Task.FromResult(ConfigFlowResult.Complete("Lunatic Assist",
			new Dictionary<string, ConfigFlowValue>(StringComparer.Ordinal)
			{
				[AssistEndpoint.UrlKey] = ConfigFlowValue.Plain(server.AbsoluteUri)
			}));
	}

	private static ConfigFlowStep Step()
	{
		return new ConfigFlowStep
		{
			StepId = StepId,
			Title = Strings.Title(),
			Description = Strings.Description(),
			Fields =
			[
				ActionParameter.Text(AssistEndpoint.UrlKey,
					Strings.UrlLabel(),
					Strings.UrlDescription(),
					defaultValue: AssistEndpoint.DefaultUrl,
					required: true)
			]
		};
	}
}
