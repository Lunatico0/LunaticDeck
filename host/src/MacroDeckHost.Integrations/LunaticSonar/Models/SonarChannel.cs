namespace MacroDeckHost.Integrations.LunaticSonar.Models;

internal enum SonarChannel
{
	Master,
	Media,
	Chat,
	Aux
}

internal static class SonarChannels
{
	public static readonly IReadOnlyList<SonarChannel> All =
		[SonarChannel.Master, SonarChannel.Media, SonarChannel.Chat, SonarChannel.Aux];

	// The path segment Sonar's classic volume route uses for each channel.
	public static string RouteName(SonarChannel channel)
	{
		return channel switch
		{
			SonarChannel.Master => "master",
			SonarChannel.Media => "media",
			SonarChannel.Chat => "chatRender",
			_ => "aux"
		};
	}

	// Fixed names: decks bind these with valueVariable, so they never change.
	public static string VariableName(SonarChannel channel)
	{
		return channel switch
		{
			SonarChannel.Master => "sonar_master_volume_percent",
			SonarChannel.Media => "sonar_media_volume_percent",
			SonarChannel.Chat => "sonar_chat_volume_percent",
			_ => "sonar_aux_volume_percent"
		};
	}

	public static string VariableId(SonarChannel channel)
	{
		return VariableName(channel).Replace('_', '-');
	}

	public static bool TryParseVariableId(string localId, out SonarChannel channel)
	{
		foreach (var candidate in All)
		{
			if (string.Equals(VariableId(candidate), localId, StringComparison.Ordinal))
			{
				channel = candidate;
				return true;
			}
		}

		channel = default;
		return false;
	}
}
