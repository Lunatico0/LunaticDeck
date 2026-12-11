using MacroDeckHost.Integrations.Spotify;
using MacroDeckHost.Platform.Demand;
using System.Net;
using MacroDeck.Sdk.MusicPlayer;
using MacroDeckHost.Integrations.Spotify.Auth;
using MacroDeckHost.Integrations.Spotify.Protocol;
using MacroDeckHost.Integrations.Spotify.Providers;
using MacroDeckHost.Tests.UnitTests.Auth;
using Serilog;
using SpotifyAPI.Web;
using SpotifyAPI.Web.Http;

namespace MacroDeckHost.Tests.UnitTests.Spotify;

[TestFixture]
internal sealed class SpotifyMusicPlayerPollGateTests
{
	private static readonly TimeSpan _hangGuard = TimeSpan.FromSeconds(10);

	[Test]
	public void The_Spotify_integration_is_aware_of_the_demand_gate()
	{
		Assert.That(new SpotifyIntegration(), Is.InstanceOf<IPollDemandAware>());
	}

	[Test]
	public async Task A_closed_gate_parks_the_poll_without_reads_or_timers()
	{
		var time = new ManualTimeProvider();
		var transport = new Transport(Playback("Track 1", true));
		var gate = new PollDemandGate();
		gate.Set(false);
		var (player, tokens) = CreatePlayer(transport, time, gate);

		try
		{
			await WaitForAsync(() => player.IsParked);
			var scheduled = time.ScheduledCount;

			// A playing track would be read every 3 seconds, a paused one every 5, an idle one every 10.
			time.Advance(TimeSpan.FromMinutes(5));
			await Task.Delay(50);

			Assert.Multiple(() =>
			{
				Assert.That(transport.Reads, Is.EqualTo(1), "only the read that opened the connection");
				Assert.That(time.ScheduledCount, Is.EqualTo(scheduled), "a parked loop arms no timer");
			});
		}
		finally
		{
			await Close(player, tokens);
		}
	}

	[Test]
	public async Task Opening_the_gate_reads_at_once_and_shows_the_real_state_after_a_pause_and_other_songs()
	{
		var time = new ManualTimeProvider();
		var transport = new Transport(Playback("Track 1", true));
		var gate = new PollDemandGate();
		gate.Set(false);
		var (player, tokens) = CreatePlayer(transport, time, gate);

		try
		{
			await WaitForAsync(() => player.IsParked);

			// Four songs later, paused from the Spotify app: the player never saw any of it.
			transport.Body = Playback("Track 5", false);
			gate.Set(true);

			var state = await player.GetStateAsync().WaitAsync(_hangGuard);

			Assert.Multiple(() =>
			{
				Assert.That(state.TrackName, Is.EqualTo("Track 5"));
				Assert.That(state.PlaybackState, Is.EqualTo(PlaybackState.Paused));
				Assert.That(transport.Reads, Is.EqualTo(2), "one immediate read, no clock advance needed");
			});
		}
		finally
		{
			await Close(player, tokens);
		}
	}

	[Test]
	public async Task The_state_is_not_served_from_the_stale_cache_while_the_reopening_read_is_in_flight()
	{
		var time = new ManualTimeProvider();
		var transport = new Transport(Playback("Track 1", true));
		var gate = new PollDemandGate();
		gate.Set(false);
		var (player, tokens) = CreatePlayer(transport, time, gate);

		try
		{
			await WaitForAsync(() => player.IsParked);

			transport.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			transport.Body = Playback("Track 9", true);
			gate.Set(true);

			var pending = player.GetStateAsync();
			await WaitForAsync(() => transport.Reads == 2);
			await Task.Delay(50);

			Assert.That(pending.IsCompleted, Is.False, "the cache still says Track 1");

			transport.Hold.SetResult();
			var state = await pending.WaitAsync(_hangGuard);

			Assert.That(state.TrackName, Is.EqualTo("Track 9"));
		}
		finally
		{
			await Close(player, tokens);
		}
	}

	[Test]
	public async Task An_explicit_refresh_while_parked_reads_once_and_parks_again()
	{
		var time = new ManualTimeProvider();
		var transport = new Transport(Playback("Track 1", true));
		var gate = new PollDemandGate();
		gate.Set(false);
		var (player, tokens) = CreatePlayer(transport, time, gate);

		try
		{
			await WaitForAsync(() => player.IsParked);

			transport.Body = Playback("Track 2", true);
			var state = await player.RefreshStateAsync().WaitAsync(_hangGuard);
			await WaitForAsync(() => player.IsParked);

			Assert.Multiple(() =>
			{
				Assert.That(state.TrackName, Is.EqualTo("Track 2"));
				Assert.That(transport.Reads, Is.EqualTo(2));
			});
		}
		finally
		{
			await Close(player, tokens);
		}
	}

	[Test]
	public async Task A_closed_gate_again_parks_the_loop_after_it_resumed()
	{
		var time = new ManualTimeProvider();
		var transport = new Transport(Playback("Track 1", true));
		var gate = new PollDemandGate();
		gate.Set(false);
		var (player, tokens) = CreatePlayer(transport, time, gate);

		try
		{
			await WaitForAsync(() => player.IsParked);
			gate.Set(true);
			await WaitForAsync(() => transport.Reads == 2 && !player.IsParked);

			gate.Set(false);
			// The next read was already due at 3 seconds: it still happens, then the loop parks.
			time.Advance(TimeSpan.FromSeconds(3));
			await WaitForAsync(() => transport.Reads == 3 && player.IsParked);
			var scheduled = time.ScheduledCount;

			time.Advance(TimeSpan.FromMinutes(5));
			await Task.Delay(50);

			Assert.Multiple(() =>
			{
				Assert.That(transport.Reads, Is.EqualTo(3));
				Assert.That(time.ScheduledCount, Is.EqualTo(scheduled));
			});
		}
		finally
		{
			await Close(player, tokens);
		}
	}

	private static async Task WaitForAsync(Func<bool> condition)
	{
		for (var attempt = 0; attempt < 500 && !condition(); attempt++)
		{
			await Task.Delay(10);
		}

		Assert.That(condition(), Is.True, "the condition was not reached in time");
	}

	private static async Task Close(SpotifyMusicPlayer player, SpotifyTokenManager tokens)
	{
		await player.DisconnectAsync();
		player.Dispose();
		tokens.Dispose();
	}

	private static (SpotifyMusicPlayer Player, SpotifyTokenManager Tokens) CreatePlayer(
		IHTTPClient http,
		TimeProvider timeProvider,
		PollDemandGate gate)
	{
		var tokens = new SpotifyTokenManager(Guid.NewGuid(),
			"client-id",
			"client-secret",
			SpotifyTokenSnapshot.FromStored("token",
				"stored-refresh",
				DateTime.UtcNow + TimeSpan.FromHours(1),
				SpotifyTokenManager.RefreshMargin),
			new FakeSpotifyOAuthClient(),
			new SpotifyTokenPersister(new RecordingIntegrationConfig(), new LoggerConfiguration().CreateLogger()),
			new LoggerConfiguration().CreateLogger());
		var player = new SpotifyMusicPlayer(timeProvider: timeProvider, autonomousPolling: true, pollGate: gate);
		var config = SpotifyClientConfig.CreateDefault()
			.WithAuthenticator(new SpotifyAccessTokenAuthenticator(tokens))
			.WithHTTPClient(http)
			.WithRetryHandler(new SpotifyRetryHandler());
		player.Connect(config, tokens);

		return (player, tokens);
	}

	private static string Playback(string track, bool isPlaying)
	{
		return $$"""
				 {
				   "device": { "id": "dev-1", "is_active": true, "name": "Desk", "type": "Computer", "volume_percent": 55 },
				   "repeat_state": "off",
				   "shuffle_state": false,
				   "progress_ms": 1000,
				   "is_playing": {{isPlaying.ToString().ToLowerInvariant()}},
				   "currently_playing_type": "track",
				   "item": {
				     "type": "track",
				     "id": "{{track.Replace(' ', '-')}}",
				     "uri": "spotify:track:{{track.Replace(' ', '-')}}",
				     "name": "{{track}}",
				     "duration_ms": 200000,
				     "artists": [{ "name": "Artist" }],
				     "album": { "name": "Album", "images": [] }
				   }
				 }
				 """;
	}

	private sealed class Transport(string body) : IHTTPClient
	{
		private int _reads;

		public string Body { get; set; } = body;

		public TaskCompletionSource? Hold { get; set; }

		public int Reads => Volatile.Read(ref _reads);

		public async Task<IResponse> DoRequest(IRequest request, CancellationToken cancel)
		{
			var isPlaybackRead = request.Method == HttpMethod.Get
				&& request.Endpoint.ToString().Contains("me/player", StringComparison.Ordinal)
				&& !request.Endpoint.ToString().Contains("devices", StringComparison.Ordinal);

			if (!isPlaybackRead)
			{
				return Json(HttpStatusCode.NoContent, string.Empty);
			}

			Interlocked.Increment(ref _reads);
			var hold = Hold;
			var current = Body;

			if (hold is not null)
			{
				await hold.Task.WaitAsync(cancel);
			}

			return Json(HttpStatusCode.OK, current);
		}

		public void SetRequestTimeout(TimeSpan timeout)
		{
		}

		public void Dispose()
		{
		}
	}

	private static Response Json(HttpStatusCode statusCode, string body)
	{
		return new Response(new Dictionary<string, string>())
		{
			StatusCode = statusCode,
			ContentType = "application/json",
			Body = body
		};
	}
}
