namespace MacroDeck.Plugin.Protocol.Handshake;

/// <summary>
/// Why the host accepted or rejected one <see cref="DeclaredIntegration" />. Strings rather than an enum,
/// like every other wire vocabulary here: the shared serializer has no string enum converter, so an enum
/// would travel by ordinal and its declaration order would silently become the contract.
/// </summary>
public static class IntegrationNegotiationReasons
{
	/// <summary>The integration is registered under the declared id.</summary>
	public const string Accepted = "accepted";

	/// <summary>The id is malformed, or is neither the plugin id nor under it.</summary>
	public const string IdNotAllowed = "id_not_allowed";

	/// <summary>A built-in integration already owns the id.</summary>
	public const string ConflictsWithBuiltIn = "conflicts_with_built_in";

	/// <summary>The same id appears more than once in the request.</summary>
	public const string Duplicate = "duplicate";

	/// <summary>A reserved legacy id needs a plugin whose installed version the host admitted as trusted.</summary>
	public const string NotTrusted = "not_trusted";

	/// <summary>A reserved legacy id is never granted to a plugin that registered itself (developer token or
	/// pairing); only a plugin the host installed and launched may claim one.</summary>
	public const string DevelopmentPlugin = "development_plugin";

	/// <summary>The installed plugin's manifest lists its integrations and this id is not among them.</summary>
	public const string NotInManifest = "not_in_manifest";

	public static readonly IReadOnlyList<string> All =
	[
		Accepted, IdNotAllowed, ConflictsWithBuiltIn, Duplicate, NotTrusted, DevelopmentPlugin, NotInManifest
	];

	private static readonly HashSet<string> _known = new(All, StringComparer.Ordinal);

	public static bool IsKnown(string? reason)
	{
		return reason is not null && _known.Contains(reason);
	}
}
