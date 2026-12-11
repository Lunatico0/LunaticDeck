using System.Globalization;
using System.Net;
using System.Text.Json;
using MacroDeckHost.Integrations.LunaticSonar.Models;

namespace MacroDeckHost.Integrations.LunaticSonar.Protocol;

internal enum SonarMode
{
	Classic,
	Stream
}

internal sealed record SonarVolumes(double? Master, double? Media, double? Chat, double? Aux)
{
	public double? For(SonarChannel channel)
	{
		return channel switch
		{
			SonarChannel.Master => Master,
			SonarChannel.Media => Media,
			SonarChannel.Chat => Chat,
			_ => Aux
		};
	}
}

// Parses what SteelSeries GG and Sonar answer and builds the only addresses this integration may call.
// Every address is checked against the two loopback literals: nothing here ever points off this PC.
internal static class SonarProtocol
{
	public static string? ParseCorePropsAddress(string json)
	{
		return Read(json, root =>
			root.ValueKind == JsonValueKind.Object &&
			root.TryGetProperty("ggEncryptedAddress", out var address) &&
			address.ValueKind == JsonValueKind.String
				? address.GetString()
				: null);
	}

	public static Uri? ToGgBaseUri(string? address)
	{
		if (string.IsNullOrWhiteSpace(address) || address.Contains('/', StringComparison.Ordinal))
		{
			return null;
		}

		if (!Uri.TryCreate("https://" + address + "/", UriKind.Absolute, out var uri) ||
			uri.IsDefaultPort ||
			!string.Equals(uri.Authority, address, StringComparison.OrdinalIgnoreCase) ||
			!IsLoopbackHost(uri.Host))
		{
			return null;
		}

		return uri;
	}

	public static Uri? ParseSubAppsWebServer(string json)
	{
		return Read(json, root =>
		{
			if (root.ValueKind != JsonValueKind.Object ||
				!root.TryGetProperty("subApps", out var subApps) ||
				subApps.ValueKind != JsonValueKind.Object ||
				!subApps.TryGetProperty("sonar", out var sonar) ||
				sonar.ValueKind != JsonValueKind.Object)
			{
				return null;
			}

			if (!IsTrue(sonar, "isEnabled") || !IsTrue(sonar, "isReady") || !IsTrue(sonar, "isRunning"))
			{
				return null;
			}

			return sonar.TryGetProperty("metadata", out var metadata) &&
				metadata.ValueKind == JsonValueKind.Object &&
				metadata.TryGetProperty("webServerAddress", out var address) &&
				address.ValueKind == JsonValueKind.String
					? ToWebServerUri(address.GetString())
					: null;
		});
	}

	public static Uri? ToWebServerUri(string? address)
	{
		if (string.IsNullOrWhiteSpace(address) ||
			!Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
			(uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
			!string.IsNullOrEmpty(uri.UserInfo) ||
			!IsLoopbackHost(uri.Host))
		{
			return null;
		}

		var path = uri.AbsolutePath.EndsWith('/') ? uri.AbsolutePath : uri.AbsolutePath + "/";
		return new UriBuilder(uri.Scheme, uri.Host, uri.Port, path).Uri;
	}

	public static SonarMode? ParseMode(string json)
	{
		return Read<SonarMode?>(json, root =>
		{
			if (root.ValueKind != JsonValueKind.String)
			{
				return null;
			}

			var mode = root.GetString();
			if (string.Equals(mode, "classic", StringComparison.OrdinalIgnoreCase))
			{
				return SonarMode.Classic;
			}

			return string.Equals(mode, "stream", StringComparison.OrdinalIgnoreCase) ? SonarMode.Stream : null;
		});
	}

	public static SonarVolumes? ParseClassicVolumes(string json)
	{
		return Read(json, root =>
		{
			if (root.ValueKind != JsonValueKind.Object)
			{
				return null;
			}

			// Sonar nests the master per mode ({"masters":{"stream":{},"classic":{"volume":0.7}}}), like each device.
			double? master = null;
			if (root.TryGetProperty("masters", out var masters) &&
				masters.ValueKind == JsonValueKind.Object &&
				masters.TryGetProperty("classic", out var classicMaster) &&
				classicMaster.ValueKind == JsonValueKind.Object)
			{
				master = Volume(classicMaster);
			}

			double? Device(string name)
			{
				return root.TryGetProperty("devices", out var devices) &&
					devices.ValueKind == JsonValueKind.Object &&
					devices.TryGetProperty(name, out var device) &&
					device.ValueKind == JsonValueKind.Object &&
					device.TryGetProperty("classic", out var classic) &&
					classic.ValueKind == JsonValueKind.Object
						? Volume(classic)
						: null;
			}

			return new SonarVolumes(
				master,
				Device(SonarChannels.RouteName(SonarChannel.Media)),
				Device(SonarChannels.RouteName(SonarChannel.Chat)),
				Device(SonarChannels.RouteName(SonarChannel.Aux)));
		});
	}

	// Only the two loopback literals count: a name like "localhost" could be pointed elsewhere by a hosts file.
	public static bool IsLoopbackHost(string? host)
	{
		if (string.IsNullOrWhiteSpace(host))
		{
			return false;
		}

		var literal = host.Trim('[', ']');
		return IPAddress.TryParse(literal, out var address) &&
			(address.Equals(IPAddress.Loopback) || address.Equals(IPAddress.IPv6Loopback));
	}

	public static Uri VolumeWriteUri(Uri webServer, SonarChannel channel, double level)
	{
		var value = level.ToString("0.##", CultureInfo.InvariantCulture);
		return new Uri(webServer, $"volumeSettings/classic/{SonarChannels.RouteName(channel)}/Volume/{value}");
	}

	// The device id carries braces and dots, and is data from Sonar: it travels as one encoded path segment.
	public static Uri RedirectionWriteUri(Uri webServer, string channelId, string deviceId)
	{
		return new Uri(webServer,
			$"classicRedirections/{Uri.EscapeDataString(channelId)}/deviceId/{Uri.EscapeDataString(deviceId)}");
	}

	// Active physical outputs only: no capture devices, no Sonar virtual devices, nothing unplugged.
	public static IReadOnlyList<SonarOutputDevice> ParseOutputDevices(string json)
	{
		return Read<IReadOnlyList<SonarOutputDevice>>(json, root =>
		{
			if (root.ValueKind != JsonValueKind.Array)
			{
				return null;
			}

			List<SonarOutputDevice> devices = [];
			foreach (var item in root.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.Object &&
					Text(item, "dataFlow") == "render" &&
					Text(item, "state") == "active" &&
					item.TryGetProperty("isVad", out var vad) && vad.ValueKind == JsonValueKind.False &&
					Text(item, "id") is { Length: > 0 } id)
				{
					devices.Add(new SonarOutputDevice(id, Text(item, "friendlyName") is { Length: > 0 } name ? name : id));
				}
			}

			return devices;
		}) ?? [];
	}

	// The device each channel plays on right now: [{"id":"game","deviceId":"{...}.{...}","isRunning":true}, ...].
	public static IReadOnlyDictionary<string, string> ParseRedirections(string json)
	{
		return Read<IReadOnlyDictionary<string, string>>(json, root =>
		{
			if (root.ValueKind != JsonValueKind.Array)
			{
				return null;
			}

			Dictionary<string, string> current = new(StringComparer.Ordinal);
			foreach (var item in root.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.Object &&
					Text(item, "id") is { Length: > 0 } channel &&
					Text(item, "deviceId") is { Length: > 0 } device)
				{
					current[channel] = device;
				}
			}

			return current;
		}) ?? new Dictionary<string, string>();
	}

	private static string? Text(JsonElement element, string name)
	{
		return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
			? value.GetString()
			: null;
	}

	private static double? Volume(JsonElement element)
	{
		return element.TryGetProperty("volume", out var volume) &&
			volume.ValueKind == JsonValueKind.Number &&
			volume.TryGetDouble(out var value) &&
			double.IsFinite(value)
				? value
				: null;
	}

	private static bool IsTrue(JsonElement element, string name)
	{
		return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
	}

	private static T? Read<T>(string json, Func<JsonElement, T?> read)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return default;
		}

		try
		{
			using var document = JsonDocument.Parse(json);
			return read(document.RootElement);
		}
		catch (JsonException)
		{
			return default;
		}
	}
}
