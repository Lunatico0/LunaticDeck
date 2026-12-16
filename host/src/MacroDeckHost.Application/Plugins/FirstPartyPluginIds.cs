namespace MacroDeckHost.Application.Plugins;

/// <summary>The plugin id namespace reserved for LunaticDeck's own plugins. The installer admits an id under it
/// only when its artifact verifies as trusted, and the integration negotiator lets only such a plugin claim a
/// reserved legacy integration id, so the two must read the same prefix.</summary>
public static class FirstPartyPluginIds
{
	/// <summary>Every first-party plugin id starts with this prefix, dot included, so a plugin named
	/// <c>com.codebypittana.lunaticdeckx</c> is not first party. Lowercase, because plugin ids are.</summary>
	public const string Prefix = "com.codebypittana.lunaticdeck.";

	/// <summary>The prefix used before the app identifier moved to com.codebypittana. It stays reserved so
	/// nobody can claim it and an id issued under it keeps its first-party standing.</summary>
	private const string LegacyPrefix = "io.github.lunatico0.lunaticdeck.";

	public static bool IsFirstParty(string pluginId)
	{
		ArgumentNullException.ThrowIfNull(pluginId);

		return pluginId.StartsWith(Prefix, StringComparison.Ordinal)
			|| pluginId.StartsWith(LegacyPrefix, StringComparison.Ordinal);
	}
}
