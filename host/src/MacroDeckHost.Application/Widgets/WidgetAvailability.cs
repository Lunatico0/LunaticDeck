using System.Text.Json;
using MacroDeckHost.Application.Actions;
using MacroDeckHost.Application.Integrations;

namespace MacroDeckHost.Application.Widgets;

/// <summary>
/// Whether a key can run right now: false when an integration its flows call is disabled, or when its
/// state provider reports the reserved <see cref="UnavailableStateId" /> state. The phone shows such a key
/// dimmed, and <see cref="WidgetTriggerService" /> refuses a press on it.
/// </summary>
public static class WidgetAvailability
{
	/// <summary>The state id a provider reports when the thing it watches cannot be reached.</summary>
	public const string UnavailableStateId = "unavailable";

	/// <summary>Every integration an enabled action block in the widget's flows calls. Empty when the
	/// widget has no flows or they cannot be parsed.</summary>
	public static IReadOnlySet<string> IntegrationIds(string? widgetData)
	{
		var ids = new HashSet<string>(StringComparer.Ordinal);

		try
		{
			foreach (var flow in ActionFlowJson.ParseFlows(widgetData))
			{
				Collect(flow.Children, ids);
			}
		}
		catch (JsonException)
		{
			ids.Clear();
		}

		return ids;
	}

	public static bool IsUnavailable(
		IReadOnlySet<string> integrationIds,
		string? activeStateId,
		IIntegrationRegistry? integrations)
	{
		ArgumentNullException.ThrowIfNull(integrationIds);

		if (string.Equals(activeStateId, UnavailableStateId, StringComparison.Ordinal))
		{
			return true;
		}

		return integrations is not null && integrationIds.Any(id => !integrations.IsEnabled(id));
	}

	public static bool IsUnavailable(string? widgetData, string? activeStateId, IIntegrationRegistry? integrations)
	{
		return IsUnavailable(IntegrationIds(widgetData), activeStateId, integrations);
	}

	private static void Collect(IEnumerable<ActionBlock>? blocks, HashSet<string> ids)
	{
		if (blocks is null)
		{
			return;
		}

		foreach (var block in blocks)
		{
			if (block.Disabled)
			{
				continue;
			}

			if (ActionFlowJson.IsActionBlock(block.Type, block.IntegrationId, block.BlockType)
				&& ActionFlowJson.ResolveActionIdentity(block.IntegrationId, block.ActionId, block.BlockType)
					.IntegrationId is { } integrationId)
			{
				ids.Add(integrationId);
			}

			Collect(block.Children, ids);

			foreach (var branch in block.Branches ?? [])
			{
				Collect(branch.Children, ids);
			}
		}
	}
}
