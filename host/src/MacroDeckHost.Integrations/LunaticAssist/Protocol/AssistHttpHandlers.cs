namespace MacroDeckHost.Integrations.LunaticAssist.Protocol;

// The real HTTP handler, built through IntegrationHttp like every integration transport.
internal static class AssistHttpHandlers
{
	public static HttpMessageHandler Create()
	{
		return IntegrationHttp.CreateHandler(handler =>
		{
			handler.ConnectTimeout = AssistClient.RequestTimeout;
			handler.UseProxy = false;
			handler.AllowAutoRedirect = false;
			handler.UseCookies = false;
			handler.PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30);
		});
	}
}
