namespace MacroDeckHost.Integrations.LunaticSonar.Models;

// A physical output device Sonar can send a channel to.
internal sealed record SonarOutputDevice(string Id, string Name);

// The channels whose output device can be changed. These are Sonar's classicRedirections ids; "mic" is an
// input and is left out on purpose.
internal static class SonarOutputChannels
{
	public static readonly IReadOnlyList<string> Ids = ["game", "chat", "media", "aux"];

	public static bool IsKnown(string? id)
	{
		return id is not null && Ids.Contains(id, StringComparer.Ordinal);
	}
}
