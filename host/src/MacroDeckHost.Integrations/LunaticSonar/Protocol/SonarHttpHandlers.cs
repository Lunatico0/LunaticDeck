using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;

namespace MacroDeckHost.Integrations.LunaticSonar.Protocol;

// The real HTTP handlers. Both refuse to open a socket to anything but 127.0.0.1 or ::1, and only the
// GG handler accepts GG's self-signed certificate. No global TLS setting and no other client is touched.
internal static class SonarHttpHandlers
{
	public static HttpMessageHandler CreateGg()
	{
		return Create(handler => handler.SslOptions.RemoteCertificateValidationCallback = AcceptLoopbackCertificate);
	}

	public static HttpMessageHandler CreateWeb()
	{
		return Create(null);
	}

	// Built through IntegrationHttp like every integration transport, then narrowed to loopback only.
	private static HttpMessageHandler Create(Action<SocketsHttpHandler>? extra)
	{
		return IntegrationHttp.CreateHandler(handler =>
		{
			handler.ConnectTimeout = SonarClient.RequestTimeout;
			handler.UseProxy = false;
			handler.AllowAutoRedirect = false;
			handler.UseCookies = false;
			handler.PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30);
			handler.ConnectCallback = ConnectLoopbackOnlyAsync;
			extra?.Invoke(handler);
		});
	}

	private static async ValueTask<Stream> ConnectLoopbackOnlyAsync(
		SocketsHttpConnectionContext context,
		CancellationToken cancellationToken)
	{
		var endpoint = context.DnsEndPoint;
		if (!SonarProtocol.IsLoopbackHost(endpoint.Host) ||
			!IPAddress.TryParse(endpoint.Host.Trim('[', ']'), out var address))
		{
			throw new HttpRequestException("Sonar is only reached on this PC's loopback address.");
		}

		var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
		try
		{
			await socket.ConnectAsync(new IPEndPoint(address, endpoint.Port), cancellationToken).ConfigureAwait(false);
			return new NetworkStream(socket, ownsSocket: true);
		}
		catch
		{
			socket.Dispose();
			throw;
		}
	}

	// GG serves a self-signed certificate on loopback. The connect callback above only ever opens loopback
	// sockets, so a certificate reaching this point comes from this PC.
	private static bool AcceptLoopbackCertificate(
		object sender,
		X509Certificate? certificate,
		X509Chain? chain,
		SslPolicyErrors errors)
	{
		if (errors == SslPolicyErrors.None)
		{
			return true;
		}

		return sender is SslStream stream &&
			(string.IsNullOrEmpty(stream.TargetHostName) || SonarProtocol.IsLoopbackHost(stream.TargetHostName));
	}
}
