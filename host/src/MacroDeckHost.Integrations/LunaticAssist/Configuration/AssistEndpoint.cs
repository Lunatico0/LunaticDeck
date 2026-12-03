namespace MacroDeckHost.Integrations.LunaticAssist.Configuration;

// The server address: http or https with a host, ending in "/" so the API paths resolve under it.
internal static class AssistEndpoint
{
	public const string UrlKey = "url";

	public const string DefaultUrl = "http://127.0.0.1:4521";

	public static readonly Uri Default = new(DefaultUrl + "/");

	public static bool TryParse(string? text, out Uri server)
	{
		server = Default;
		if (string.IsNullOrWhiteSpace(text) ||
			!Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) ||
			(uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
			string.IsNullOrEmpty(uri.Host) ||
			!string.IsNullOrEmpty(uri.Query) ||
			!string.IsNullOrEmpty(uri.Fragment))
		{
			return false;
		}

		var path = uri.AbsolutePath.EndsWith('/') ? uri.AbsolutePath : uri.AbsolutePath + "/";
		server = new UriBuilder(uri) { Path = path }.Uri;
		return true;
	}

	// A missing or unreadable stored value falls back to the default address.
	public static Uri Resolve(string? stored)
	{
		return TryParse(stored, out var server) ? server : Default;
	}
}
