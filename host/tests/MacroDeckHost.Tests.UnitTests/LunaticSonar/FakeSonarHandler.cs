using System.Globalization;
using System.Net;
using System.Text;

namespace MacroDeckHost.Tests.UnitTests.LunaticSonar;

// Answers Sonar requests from a route table and records every request, so a test can assert what was
// sent without touching the real Sonar on this PC.
internal sealed class FakeSonarHandler : HttpMessageHandler
{
	public const string GgBase = "https://127.0.0.1:6327/";
	public const string WebBase = "http://127.0.0.1:63769/";

	public const string CoreProps = """{"address":"127.0.0.1:6327","ggEncryptedAddress":"127.0.0.1:6327"}""";

	public const string SubApps = """
		{"subApps":{"sonar":{"isEnabled":true,"isReady":true,"isRunning":true,
		"metadata":{"webServerAddress":"http://127.0.0.1:63769"}}}}
		""";

	private readonly Lock _lock = new();
	private readonly List<string> _requests = [];

	public string Mode { get; set; } = "\"classic\"";

	public double Master { get; set; } = 0.7;
	public double Media { get; set; } = 0.5;
	public double Chat { get; set; } = 0.3;
	public double Aux { get; set; } = 0.1;

	public string SubAppsBody { get; set; } = SubApps;

	// When set, every request fails as if Sonar were not listening.
	public bool Offline { get; set; }

	public IReadOnlyList<string> Requests
	{
		get
		{
			lock (_lock)
			{
				return [.. _requests];
			}
		}
	}

	public IReadOnlyList<string> Puts => [.. Requests.Where(r => r.StartsWith("PUT ", StringComparison.Ordinal))];

	public void Clear()
	{
		lock (_lock)
		{
			_requests.Clear();
		}
	}

	public string VolumeSettings()
	{
		static string Device(string name, double volume)
		{
			return "\"" + name + "\":{\"classic\":{\"volume\":" + volume.ToString(CultureInfo.InvariantCulture) +
				",\"muted\":false}}";
		}

		// Same shape Sonar returns: the master is nested per mode, like each device.
		return "{\"masters\":{\"stream\":{},\"classic\":{\"volume\":" + Master.ToString(CultureInfo.InvariantCulture) +
			",\"muted\":false}}," +
			"\"devices\":{" + Device("media", Media) + "," + Device("chatRender", Chat) + "," + Device("aux", Aux) +
			"," + Device("game", 1) + "," + Device("chatCapture", 1) + "}}";
	}

	protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		var uri = request.RequestUri!.AbsoluteUri;
		lock (_lock)
		{
			_requests.Add($"{request.Method} {uri}");
		}

		if (Offline)
		{
			throw new HttpRequestException("connection refused");
		}

		var body = uri switch
		{
			GgBase + "subApps" => SubAppsBody,
			WebBase + "mode/" => Mode,
			WebBase + "volumeSettings/classic" => VolumeSettings(),
			_ when request.Method == HttpMethod.Put => string.Empty,
			_ => null
		};

		var response = body is null
			? new HttpResponseMessage(HttpStatusCode.NotFound)
			: new HttpResponseMessage(HttpStatusCode.OK)
			{
				Content = new StringContent(body, Encoding.UTF8, "application/json")
			};
		return Task.FromResult(response);
	}
}
