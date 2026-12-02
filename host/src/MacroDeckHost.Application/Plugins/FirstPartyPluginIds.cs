namespace MacroDeckHost.Application.Plugins;

/// <summary>The plugin id namespace reserved for LunaticDeck's own plugins. The installer admits an id under it
/// only when its artifact verifies as trusted, and the integration negotiator lets only such a plugin claim a
/// reserved legacy integration id, so the two must read the same prefix.</summary>
public static class FirstPartyPluginIds
{
	/// <summary>Every first-party plugin id starts with this prefix, dot included, so a plugin named
	/// <c>io.github.lunatico0.lunaticdeckx</c> is not first party.</summary>
	public const string Prefix = "io.github.lunatico0.lunaticdeck.";

	public static bool IsFirstParty(string pluginId)
	{
		ArgumentNullException.ThrowIfNull(pluginId);

		return pluginId.StartsWith(Prefix, StringComparison.Ordinal);
	}
}
