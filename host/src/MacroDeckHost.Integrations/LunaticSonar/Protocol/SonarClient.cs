using System.Net.Http.Headers;
using MacroDeckHost.Integrations.LunaticSonar.Models;

namespace MacroDeckHost.Integrations.LunaticSonar.Protocol;

// The HTTP calls to SteelSeries GG and Sonar. Two clients on purpose: only the GG one may accept GG's
// self-signed certificate, and only for a loopback address (see SonarHttpHandlers).
internal sealed class SonarClient : IDisposable
{
	public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(2);

	private readonly HttpClient _gg;
	private readonly HttpClient _web;

	public SonarClient(HttpMessageHandler ggHandler, HttpMessageHandler webHandler)
	{
		_gg = IntegrationHttp.CreateClient(ggHandler, true, RequestTimeout);
		_web = IntegrationHttp.CreateClient(webHandler, true, RequestTimeout);
		_web.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
	}

	// Returns Sonar's web server, or null when GG is not on loopback, Sonar is not up, or its address is
	// not loopback. Network failures surface as exceptions so the caller can back off.
	public async Task<Uri?> DiscoverAsync(string corePropsJson, CancellationToken cancellationToken)
	{
		var gg = SonarProtocol.ToGgBaseUri(SonarProtocol.ParseCorePropsAddress(corePropsJson));
		if (gg is null)
		{
			return null;
		}

		var body = await _gg.GetStringAsync(new Uri(gg, "subApps"), cancellationToken).ConfigureAwait(false);
		return SonarProtocol.ParseSubAppsWebServer(body);
	}

	public async Task<SonarMode?> GetModeAsync(Uri webServer, CancellationToken cancellationToken)
	{
		var body = await _web.GetStringAsync(new Uri(webServer, "mode/"), cancellationToken).ConfigureAwait(false);
		return SonarProtocol.ParseMode(body);
	}

	public async Task<SonarVolumes?> GetClassicVolumesAsync(Uri webServer, CancellationToken cancellationToken)
	{
		var body = await _web.GetStringAsync(new Uri(webServer, "volumeSettings/classic"), cancellationToken)
			.ConfigureAwait(false);
		return SonarProtocol.ParseClassicVolumes(body);
	}

	public async Task SetVolumeAsync(Uri webServer, SonarChannel channel, double level, CancellationToken cancellationToken)
	{
		using var request = new HttpRequestMessage(HttpMethod.Put, SonarProtocol.VolumeWriteUri(webServer, channel, level));
		using var response = await _web.SendAsync(request, cancellationToken).ConfigureAwait(false);
		response.EnsureSuccessStatusCode();
	}

	public async Task<IReadOnlyList<SonarOutputDevice>> GetOutputDevicesAsync(
		Uri webServer,
		CancellationToken cancellationToken)
	{
		var body = await _web.GetStringAsync(new Uri(webServer, "audioDevices"), cancellationToken)
			.ConfigureAwait(false);
		return SonarProtocol.ParseOutputDevices(body);
	}

	// The device id each channel plays on right now, by channel id.
	public async Task<IReadOnlyDictionary<string, string>> GetOutputRedirectionsAsync(
		Uri webServer,
		CancellationToken cancellationToken)
	{
		var body = await _web.GetStringAsync(new Uri(webServer, "classicRedirections"), cancellationToken)
			.ConfigureAwait(false);
		return SonarProtocol.ParseRedirections(body);
	}

	public async Task SetOutputDeviceAsync(
		Uri webServer,
		string channelId,
		string deviceId,
		CancellationToken cancellationToken)
	{
		using var request = new HttpRequestMessage(HttpMethod.Put,
			SonarProtocol.RedirectionWriteUri(webServer, channelId, deviceId));
		using var response = await _web.SendAsync(request, cancellationToken).ConfigureAwait(false);
		response.EnsureSuccessStatusCode();
	}

	public void Dispose()
	{
		_gg.Dispose();
		_web.Dispose();
	}
}
