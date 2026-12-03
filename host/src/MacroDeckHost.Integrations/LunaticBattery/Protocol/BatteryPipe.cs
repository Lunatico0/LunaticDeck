using System.IO.Pipes;

namespace MacroDeckHost.Integrations.LunaticBattery.Protocol;

// Opens the named pipe Lunatic Battery serves on this PC.
internal static class BatteryPipe
{
	public const string DefaultName = "lunatic-battery";

	// How long to wait for the pipe before calling it "not open" and backing off.
	private const int ConnectTimeoutMilliseconds = 1000;

	public static async Task<Stream> OpenAsync(string name, CancellationToken cancellationToken)
	{
		var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
		try
		{
			await pipe.ConnectAsync(ConnectTimeoutMilliseconds, cancellationToken).ConfigureAwait(false);
			return pipe;
		}
		catch
		{
			await pipe.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}
}
