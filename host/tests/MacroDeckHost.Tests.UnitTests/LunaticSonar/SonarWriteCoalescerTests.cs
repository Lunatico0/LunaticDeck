using MacroDeckHost.Integrations.LunaticSonar.Models;
using MacroDeckHost.Integrations.LunaticSonar.Protocol;
using MacroDeckHost.Tests.UnitTests.Delegation;

namespace MacroDeckHost.Tests.UnitTests.LunaticSonar;

public class SonarWriteCoalescerTests
{
	private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(50);

	private readonly List<(SonarChannel Channel, double Level)> _sent = [];
	private FakeTimeProvider _time = null!;
	private SonarWriteCoalescer _coalescer = null!;

	[SetUp]
	public void SetUp()
	{
		_sent.Clear();
		_time = new FakeTimeProvider();
		_coalescer = new SonarWriteCoalescer((channel, level, _) =>
		{
			lock (_sent)
			{
				_sent.Add((channel, level));
			}

			return Task.CompletedTask;
		}, _time, Interval);
	}

	[TearDown]
	public void TearDown()
	{
		_coalescer.Dispose();
	}

	[Test]
	public async Task First_write_goes_out_at_once()
	{
		_coalescer.Submit(SonarChannel.Media, 0.4);
		await _coalescer.WhenIdleAsync();

		Assert.That(_sent, Is.EqualTo(new[] { (SonarChannel.Media, 0.4) }));
	}

	[Test]
	public async Task Burst_sends_the_first_and_then_only_the_final_value()
	{
		_coalescer.Submit(SonarChannel.Media, 0.1);
		_time.Advance(TimeSpan.FromMilliseconds(10));
		_coalescer.Submit(SonarChannel.Media, 0.2);
		_time.Advance(TimeSpan.FromMilliseconds(10));
		_coalescer.Submit(SonarChannel.Media, 0.3);
		await _coalescer.WhenIdleAsync();

		Assert.That(_sent, Is.EqualTo(new[] { (SonarChannel.Media, 0.1) }));

		_time.Advance(TimeSpan.FromMilliseconds(30));
		await _coalescer.WhenIdleAsync();

		Assert.That(_sent, Is.EqualTo(new[] { (SonarChannel.Media, 0.1), (SonarChannel.Media, 0.3) }));
		Assert.That(_time.ActiveTimerCount, Is.Zero);
	}

	[Test]
	public async Task At_most_one_write_per_interval_while_the_slider_keeps_moving()
	{
		for (var step = 0; step < 20; step++)
		{
			_coalescer.Submit(SonarChannel.Master, step / 100.0);
			_time.Advance(TimeSpan.FromMilliseconds(10));
		}

		_time.Advance(Interval);
		await _coalescer.WhenIdleAsync();

		Assert.That(_sent, Has.Count.LessThanOrEqualTo(5));
		Assert.That(_sent[^1], Is.EqualTo((SonarChannel.Master, 0.19)));
	}

	[Test]
	public async Task Channels_are_throttled_independently()
	{
		_coalescer.Submit(SonarChannel.Master, 0.5);
		_coalescer.Submit(SonarChannel.Chat, 0.6);
		await _coalescer.WhenIdleAsync();

		Assert.That(_sent, Is.EquivalentTo(new[] { (SonarChannel.Master, 0.5), (SonarChannel.Chat, 0.6) }));
	}

	[Test]
	public async Task A_write_after_a_quiet_interval_goes_out_at_once()
	{
		_coalescer.Submit(SonarChannel.Aux, 0.2);
		_time.Advance(TimeSpan.FromMilliseconds(80));
		_coalescer.Submit(SonarChannel.Aux, 0.9);
		await _coalescer.WhenIdleAsync();

		Assert.That(_sent, Is.EqualTo(new[] { (SonarChannel.Aux, 0.2), (SonarChannel.Aux, 0.9) }));
	}

	[Test]
	public async Task A_failed_send_does_not_stop_the_next_one()
	{
		var calls = 0;
		using var coalescer = new SonarWriteCoalescer((_, _, _) =>
		{
			calls++;
			return calls == 1 ? Task.FromException(new HttpRequestException("down")) : Task.CompletedTask;
		}, _time, Interval);

		coalescer.Submit(SonarChannel.Media, 0.1);
		coalescer.Submit(SonarChannel.Media, 0.2);
		_time.Advance(Interval);
		await coalescer.WhenIdleAsync();

		Assert.That(calls, Is.EqualTo(2));
	}

	[Test]
	public void Dispose_drops_pending_timers()
	{
		_coalescer.Submit(SonarChannel.Media, 0.1);
		_coalescer.Submit(SonarChannel.Media, 0.2);

		_coalescer.Dispose();

		Assert.That(_time.ActiveTimerCount, Is.Zero);
	}
}
