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

	public const string SpeakersId = "{0.0.0.00000000}.{aaaaaaaa-0000-0000-0000-000000000001}";
	public const string HeadsetId = "{0.0.0.00000000}.{bbbbbbbb-0000-0000-0000-000000000002}";

	public const string AudioDevices = """
		[
		{"friendlyName":"Speakers (Realtek)","id":"{0.0.0.00000000}.{aaaaaaaa-0000-0000-0000-000000000001}","dataFlow":"render","role":"none","isVad":false,"state":"active","channels":2},
		{"friendlyName":"Headset (Arctis)","id":"{0.0.0.00000000}.{bbbbbbbb-0000-0000-0000-000000000002}","dataFlow":"render","role":"none","isVad":false,"state":"active","channels":2},
		{"friendlyName":"Microphone (Arctis)","id":"{0.0.1.00000000}.{cccccccc-0000-0000-0000-000000000003}","dataFlow":"capture","role":"none","isVad":false,"state":"active","channels":1},
		{"friendlyName":"Old monitor","id":"{0.0.0.00000000}.{dddddddd-0000-0000-0000-000000000004}","dataFlow":"render","role":"none","isVad":false,"state":"disabled","channels":2},
		{"friendlyName":"SteelSeries Sonar - Gaming","id":"{0.0.0.00000000}.{eeeeeeee-0000-0000-0000-000000000005}","dataFlow":"render","role":"gaming","isVad":true,"state":"active","channels":2}
		]
		""";

	private readonly Lock _lock = new();
	private readonly List<string> _requests = [];

	public string Mode { get; set; } = "\"classic\"";

	public double Master { get; set; } = 0.7;
	public double Media { get; set; } = 0.5;
	public double Chat { get; set; } = 0.3;
	public double Aux { get; set; } = 0.1;

	public string SubAppsBody { get; set; } = SubApps;

	// What GET audioDevices answers: physical outputs, a capture device, an unplugged one and Sonar's virtual ones.
	public string AudioDevicesBody { get; set; } = AudioDevices;

	// When set, a PUT to classicRedirections answers this status instead of 200.
	public HttpStatusCode RedirectionStatus { get; set; } = HttpStatusCode.OK;

	// The device each channel is playing on, as GET classicRedirections reports it. A PUT moves it, and a test
	// can set it directly to act as a change made from Sonar itself.
	public Dictionary<string, string> Current { get; } = new()
	{
		["game"] = SpeakersId,
		["chat"] = SpeakersId,
		["media"] = SpeakersId,
		["aux"] = SpeakersId,
		["mic"] = "{0.0.1.00000000}.{cccccccc-0000-0000-0000-000000000003}"
	};

	public int Count(string prefix)
	{
		return Requests.Count(r => r.StartsWith(prefix, StringComparison.Ordinal));
	}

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

	private string Redirections()
	{
		lock (_lock)
		{
			return "[" + string.Join(",", Current.Select(pair =>
				"{\"id\":\"" + pair.Key + "\",\"deviceId\":\"" + pair.Value + "\",\"isRunning\":true}")) + "]";
		}
	}

	private void ApplyRedirection(string uri)
	{
		var parts = uri[(WebBase + "classicRedirections/").Length..].Split("/deviceId/");
		if (parts.Length == 2 && RedirectionStatus == HttpStatusCode.OK)
		{
			lock (_lock)
			{
				Current[parts[0]] = Uri.UnescapeDataString(parts[1]);
			}
		}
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

		if (request.Method == HttpMethod.Put && uri.StartsWith(WebBase + "classicRedirections/", StringComparison.Ordinal))
		{
			ApplyRedirection(uri);
		}

		var body = uri switch
		{
			GgBase + "subApps" => SubAppsBody,
			WebBase + "mode/" => Mode,
			WebBase + "volumeSettings/classic" => VolumeSettings(),
			WebBase + "audioDevices" => AudioDevicesBody,
			WebBase + "classicRedirections" => Redirections(),
			_ when request.Method == HttpMethod.Put &&
				uri.StartsWith(WebBase + "classicRedirections/", StringComparison.Ordinal) &&
				RedirectionStatus != HttpStatusCode.OK => null,
			_ when request.Method == HttpMethod.Put => string.Empty,
			_ => null
		};

		var failure = request.Method == HttpMethod.Put ? RedirectionStatus : HttpStatusCode.NotFound;
		var response = body is null
			? new HttpResponseMessage(failure)
			: new HttpResponseMessage(HttpStatusCode.OK)
			{
				Content = new StringContent(body, Encoding.UTF8, "application/json")
			};
		return Task.FromResult(response);
	}
}
