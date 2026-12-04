using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ParkingTracker.ShadowCompare.Features.Runs;

namespace ParkingTracker.ShadowCompare.Tests.Features;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Proves the scheduler with a fake clock: it waits for the run time, runs, pings after a success only and survives a failed run.
/// </summary>
public sealed class ShadowSchedulerTests
{
	#region Tests
	/// <summary>
	/// Nothing runs before the run time; at it, the run happens once and the ping follows.
	/// </summary>
	/// <returns>A task that completes when the test ended.</returns>
	[Fact]
	public async Task Scheduler_ShouldRunAtTheRunTimeAndPing()
	{
		var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero));
		var runner = Substitute.For<IShadowRunner>();
		var ping = Substitute.For<IShadowPing>();
		_ = runner.RunAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(30);
		using var scheduler = Make(runner, ping, clock);
		await scheduler.StartAsync(CancellationToken.None);
		await Task.Delay(50);
		await runner.DidNotReceive().RunAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());

		clock.Advance(TimeSpan.FromMinutes(36));
		await WaitUntilAsync(() => runner.ReceivedCalls().Any());
		await WaitUntilAsync(() => ping.ReceivedCalls().Any());
		await runner.Received(1).RunAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
		await ping.Received(1).PingAsync(Arg.Any<CancellationToken>());
		await scheduler.StopAsync(CancellationToken.None);
	}

	/// <summary>
	/// A failed run sends no ping and does not stop the scheduler, which runs again at the next time.
	/// </summary>
	/// <returns>A task that completes when the test ended.</returns>
	[Fact]
	public async Task Scheduler_WhenARunFails_ShouldNotPingAndShouldRunAgain()
	{
		var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero));
		var runner = Substitute.For<IShadowRunner>();
		var ping = Substitute.For<IShadowPing>();
		_ = runner.RunAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("boom"));
		using var scheduler = Make(runner, ping, clock);
		await scheduler.StartAsync(CancellationToken.None);
		await Task.Delay(50);

		clock.Advance(TimeSpan.FromMinutes(36));
		await WaitUntilAsync(() => runner.ReceivedCalls().Count() == 1);
		await Task.Delay(100);
		clock.Advance(TimeSpan.FromHours(1));
		await WaitUntilAsync(() => runner.ReceivedCalls().Count() == 2);
		await ping.DidNotReceive().PingAsync(Arg.Any<CancellationToken>());
		await scheduler.StopAsync(CancellationToken.None);
	}

	/// <summary>
	/// With RunOnStart, a run happens at once, before the schedule.
	/// </summary>
	/// <returns>A task that completes when the test ended.</returns>
	[Fact]
	public async Task Scheduler_WithRunOnStart_ShouldRunAtOnce()
	{
		var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero));
		var runner = Substitute.For<IShadowRunner>();
		var ping = Substitute.For<IShadowPing>();
		using var scheduler = Make(runner, ping, clock, runOnStart: true);
		await scheduler.StartAsync(CancellationToken.None);
		await WaitUntilAsync(() => ping.ReceivedCalls().Any());
		await runner.Received(1).RunAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
		await scheduler.StopAsync(CancellationToken.None);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes the scheduler.
	/// </summary>
	/// <param name="runner">The runner.</param>
	/// <param name="ping">The ping.</param>
	/// <param name="clock">The clock.</param>
	/// <param name="runOnStart">Whether it runs once at start.</param>
	/// <returns>The scheduler.</returns>
	private static ShadowScheduler Make(IShadowRunner runner, IShadowPing ping, FakeTimeProvider clock, bool runOnStart = false)
	{
		return new ShadowScheduler(runner, ping, Options.Create(new ShadowOptions { RunOnStart = runOnStart }), clock, NullLogger<ShadowScheduler>.Instance);
	}

	/// <summary>
	/// Waits until a condition holds, at most five seconds.
	/// </summary>
	/// <param name="condition">The condition.</param>
	/// <returns>A task that completes when the condition holds.</returns>
	private static async Task WaitUntilAsync(Func<bool> condition)
	{
		for (var attempt = 0; attempt < 100 && !condition(); attempt++)
		{
			await Task.Delay(50).ConfigureAwait(false);
		}

		condition().Should().BeTrue();
	}
	#endregion
}
