using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;

namespace MacroDeckHost.Tests.UnitTests.Plugins;

internal sealed class PluginWebSocketConnectionPair : IDisposable
{
	private readonly TcpClient _hostSocket;
	private readonly TcpClient _pluginSocket;

	private PluginWebSocketConnectionPair(TcpClient hostSocket, TcpClient pluginSocket)
	{
		_hostSocket = hostSocket;
		_pluginSocket = pluginSocket;

		Host = WebSocket.CreateFromStream(hostSocket.GetStream(),
			true,
			null,
			TimeSpan.FromMinutes(1));

		Plugin = WebSocket.CreateFromStream(pluginSocket.GetStream(),
			false,
			null,
			TimeSpan.FromMinutes(1));
	}

	public WebSocket Host { get; }

	public WebSocket Plugin { get; }

	// unbufferedHostSends sets SO_SNDBUF to 0 on the host side so a host send only completes once the
	// plugin side has taken the bytes. Without it, Windows (AFD) copies a whole send of any size into the
	// kernel and completes it at once whenever less than SO_SNDBUF is already queued (measured: 256 MB
	// completed synchronously against a peer that never read), so the first send never blocks there.
	public static async Task<PluginWebSocketConnectionPair> CreateAsync(bool unbufferedHostSends = false)
	{
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		try
		{
			var port = ((IPEndPoint)listener.LocalEndpoint).Port;
			var connecting = new TcpClient();
			var connect = connecting.ConnectAsync(IPAddress.Loopback, port);
			var accepted = await listener.AcceptTcpClientAsync();
			await connect;

			if (unbufferedHostSends)
			{
				accepted.Client.SendBufferSize = 0;
			}

			return new PluginWebSocketConnectionPair(accepted, connecting);
		}
		finally
		{
			listener.Stop();
		}
	}

	public void Dispose()
	{
		Host.Dispose();
		Plugin.Dispose();
		_hostSocket.Dispose();
		_pluginSocket.Dispose();
	}
}
