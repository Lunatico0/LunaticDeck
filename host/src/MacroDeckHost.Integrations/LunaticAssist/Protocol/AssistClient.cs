using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MacroDeckHost.Integrations.LunaticAssist.Models;

namespace MacroDeckHost.Integrations.LunaticAssist.Protocol;

// The three calls the deck makes to the Lunatic Assist server. The event stream has no timeout of its own:
// the request timeout only covers the response headers, and the stream lives until the server drops it or
// the integration stops.
internal sealed class AssistClient : IDisposable
{
	public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);

	private readonly HttpClient _http;
	private readonly Uri _server;

	public AssistClient(HttpMessageHandler handler, Uri server)
	{
		_http = IntegrationHttp.CreateClient(handler, true, RequestTimeout);
		_server = server;
	}

	public async Task<AssistDeck> GetDeckAsync(CancellationToken cancellationToken)
	{
		using var response = await _http.GetAsync(new Uri(_server, "api/deck"), cancellationToken)
			.ConfigureAwait(false);
		response.EnsureSuccessStatusCode();
		var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
		return AssistProtocol.ParseDeck(json)
			?? throw new InvalidDataException("Lunatic Assist answered a deck this host does not read.");
	}

	// The caller owns the response and disposes it to close the stream.
	public async Task<HttpResponseMessage> OpenEventsAsync(CancellationToken cancellationToken)
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(_server, "api/events"));
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
		var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
			.ConfigureAwait(false);
		try
		{
			response.EnsureSuccessStatusCode();
			return response;
		}
		catch
		{
			response.Dispose();
			throw;
		}
	}

	// The server answers a send by streaming the assistant's reply. Only the status matters here, so the
	// body is never read.
	public async Task<bool> SendAsync(string conversationId, string text, CancellationToken cancellationToken)
	{
		var path = "api/chat/" + Uri.EscapeDataString(conversationId) + "/send";
		using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_server, path));
		request.Content = new StringContent(
			// "from" tells the assistant the message came from outside its app, so its open chat reloads.
			JsonSerializer.Serialize(new Dictionary<string, string> { ["text"] = text, ["from"] = "deck" }),
			Encoding.UTF8,
			"application/json");
		using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
			.ConfigureAwait(false);
		return response.IsSuccessStatusCode;
	}

	public void Dispose()
	{
		_http.Dispose();
	}
}
