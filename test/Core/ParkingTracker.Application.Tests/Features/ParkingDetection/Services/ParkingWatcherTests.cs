using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.ParkingDetection.Commands.HandleParked;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects.Motion;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Tests.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="ParkingWatcher"/>: a car trip followed by three minutes at the same place sends one command
///              from a scope of its own, the same stop is never sent twice even when two looks race, nothing is sent without a trip,
///              a cached fix is dropped, activity transitions reach the detector, a failed command is reported by the result, a
///              stop found with the app on screen is passed to the listener of the screen, the mode of the service follows the
///              trip, and the loop looks by itself and ends when cancelled.
/// </summary>
public sealed class ParkingWatcherTests : IDisposable
{
	#region Constants
	/// <summary>
	/// The accuracy of every fix of the tests, in metres.
	/// </summary>
	private const double Accuracy = 6;

	/// <summary>
	/// Degrees of latitude per metre.
	/// </summary>
	private const double DegreesPerMetre = 1 / 111_195.0;

	/// <summary>
	/// The speed of a car in town in metres per second.
	/// </summary>
	private const double CarSpeed = 8.3;
	#endregion

	#region Static Instances
	/// <summary>
	/// Where the trip starts.
	/// </summary>
	private static readonly GeoPoint Origin = new(50.8265, 4.3650);

	/// <summary>
	/// The outcome of a command that sent a notification.
	/// </summary>
	private static readonly ParkedOutcome Notified = new("Paid parking", ParkedDelivery.Notified);
	#endregion

	#region Fields
	/// <summary>
	/// The mediator substitute that receives the command.
	/// </summary>
	private readonly ISender sender = Substitute.For<ISender>();

	/// <summary>
	/// The fake clock the watcher reads.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 11, 17, 10, 0, 0, TimeSpan.Zero));

	/// <summary>
	/// The provider that supplies the scopes, with the substitute registered in it.
	/// </summary>
	private readonly ServiceProvider provider;

	/// <summary>
	/// The watcher under test.
	/// </summary>
	private readonly ParkingWatcher watcher;

	/// <summary>
	/// The metres the test phone travelled north of the origin.
	/// </summary>
	private double travelledMetres;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ParkingWatcherTests"/> class.
	/// </summary>
	public ParkingWatcherTests()
	{
		sender.Send(Arg.Any<HandleParkedCommand>(), Arg.Any<CancellationToken>()).Returns(Result.Success(Notified));
		var services = new ServiceCollection();
		services.AddScoped(_ => sender);
		provider = services.BuildServiceProvider(validateScopes: true);
		watcher = new ParkingWatcher(provider.GetRequiredService<IServiceScopeFactory>(), clock, NullLogger<ParkingWatcher>.Instance);
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the place the test phone is at.
	/// </summary>
	private GeoPoint Position => new(Origin.Latitude + (travelledMetres * DegreesPerMetre), Origin.Longitude);
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		provider.Dispose();
	}
	#endregion

	#region Check Tests
	/// <summary>
	/// Verifies that after a trip and three minutes at the same place the stop is sent once, with the place of the car and the
	/// accuracy of the fix, however often the watcher looks.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_TripThenThreeMinutesStill_ShouldSendTheCommandOnce()
	{
		Move(120, CarSpeed);
		var car = Position;
		Move(200, 0);

		var first = await watcher.CheckAsync();
		var second = await watcher.CheckAsync();

		first.Should().BeTrue();
		second.Should().BeFalse();
		await sender.Received(1).Send(new HandleParkedCommand(car.Latitude, car.Longitude, Accuracy), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that two looks at the same moment send the stop once: it is acknowledged before the command is sent.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_TwoLooksAtOnce_ShouldSendTheStopOnce()
	{
		Move(120, CarSpeed);
		Move(200, 0);

		var results = await Task.WhenAll(watcher.CheckAsync(), watcher.CheckAsync(), watcher.CheckAsync());

		results.Count(found => found).Should().Be(1);
		await sender.Received(1).Send(Arg.Any<HandleParkedCommand>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that standing still for less than three minutes sends nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_StillForOneMinute_ShouldSendNothing()
	{
		Move(120, CarSpeed);
		Move(60, 0);

		var found = await watcher.CheckAsync();

		found.Should().BeFalse();
		await sender.DidNotReceiveWithAnyArgs().Send(default(HandleParkedCommand)!, default);
	}

	/// <summary>
	/// Verifies that a phone that never drove is not parked, however long it stands or walks.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_NeverDrove_ShouldSendNothing()
	{
		Move(600, 1.4);
		Move(600, 0);

		var found = await watcher.CheckAsync();

		found.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a trip made of fixes older than 30 seconds, as a cached position is, is dropped on arrival, while the same
	/// fixes handed over as cached ones count as driving evidence.
	/// </summary>
	[Fact]
	public void Observe_FixesOlderThanThirtySeconds_ShouldBeDroppedButObserveCachedKeepsThem()
	{
		var kept = new ParkingWatcher(provider.GetRequiredService<IServiceScopeFactory>(), clock, NullLogger<ParkingWatcher>.Instance);
		for (var second = 0; second < 120; second += 2)
		{
			var point = new GeoPoint(Origin.Latitude + (second * CarSpeed * DegreesPerMetre), Origin.Longitude);
			var fix = new GpsFix(point, Accuracy, CarSpeed, clock.GetUtcNow().AddSeconds(second - 200));
			watcher.Observe(fix);
			kept.ObserveCached(fix);
		}

		watcher.DecideMode(null).Should().Be(ParkingTrackingMode.Idle);
		kept.DecideMode(null).Should().Be(ParkingTrackingMode.Active);
	}

	/// <summary>
	/// Verifies that activity transitions reach the detector: leaving the vehicle and starting to walk reports the stop before
	/// three minutes, and the listeners are told about each transition.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ObserveActivity_ExitThenWalking_ShouldLetTheNextLookFindTheStop()
	{
		var seen = 0;
		watcher.ActivityObserved += (_, _) => seen++;
		Move(120, CarSpeed);
		var car = Position;
		Move(30, 0);
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow().AddMinutes(-3)));

		(await watcher.CheckAsync()).Should().BeFalse("the phone is still in a vehicle");

		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, false, clock.GetUtcNow()));
		watcher.ObserveActivity(new MotionTransition(MotionActivity.Walking, true, clock.GetUtcNow()));

		(await watcher.CheckAsync()).Should().BeTrue();
		seen.Should().Be(3);
		await sender.Received(1).Send(new HandleParkedCommand(car.Latitude, car.Longitude, Accuracy), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a command that fails is reported as not handled, and that the stop is not offered again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_CommandFails_ShouldReturnFalseAndNotRepeat()
	{
		sender.Send(Arg.Any<HandleParkedCommand>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<ParkedOutcome>(new Error("Test.Down", "down")));
		Move(120, CarSpeed);
		Move(200, 0);

		var first = await watcher.CheckAsync();
		var second = await watcher.CheckAsync();

		first.Should().BeFalse();
		second.Should().BeFalse();
		await sender.Received(1).Send(Arg.Any<HandleParkedCommand>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a stop found with the app on screen raises the event with the headline, the place and the accuracy.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_HandledOnScreen_ShouldRaiseParkedOnScreen()
	{
		sender.Send(Arg.Any<HandleParkedCommand>(), Arg.Any<CancellationToken>()).Returns(Result.Success(new ParkedOutcome("Paid parking", ParkedDelivery.OnScreen)));
		var raised = new List<ParkedOnScreenEventArgs>();
		watcher.ParkedOnScreen += (_, e) => raised.Add(e);
		Move(120, CarSpeed);
		var car = Position;
		Move(200, 0);

		var found = await watcher.CheckAsync();

		found.Should().BeTrue();
		var single = raised.Should().ContainSingle().Subject;
		single.Headline.Should().Be("Paid parking");
		single.Point.Should().Be(car);
		single.AccuracyMetres.Should().Be(Accuracy);
	}

	/// <summary>
	/// Verifies that a stop that was notified does not raise the event of the screen.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_Notified_ShouldNotRaiseParkedOnScreen()
	{
		var raised = false;
		watcher.ParkedOnScreen += (_, _) => raised = true;
		Move(120, CarSpeed);
		Move(200, 0);

		await watcher.CheckAsync();

		raised.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a reset forgets the trip.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Reset_AfterTrip_ShouldForgetTheTrip()
	{
		Move(120, CarSpeed);
		watcher.Reset();
		Move(200, 0);

		var found = await watcher.CheckAsync();

		found.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a second stop right after the first waits for the ten minute cooldown of the detector.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_SecondStopWithinTenMinutes_ShouldWaitForTheCooldown()
	{
		Move(120, CarSpeed);
		Move(200, 0);
		(await watcher.CheckAsync()).Should().BeTrue();
		Move(120, CarSpeed);
		Move(200, 0);

		(await watcher.CheckAsync()).Should().BeFalse("the first report was less than ten minutes ago");

		Move(300, 0);
		(await watcher.CheckAsync()).Should().BeTrue();
	}
	#endregion

	#region Restart Tests
	/// <summary>
	/// Verifies that a restart in the middle of a trip forgets the trip, and that a new trip after it is found as usual.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Reset_TripInProgress_ShouldForgetItAndFindTheNextTrip()
	{
		Move(120, CarSpeed);
		watcher.Reset();
		Move(200, 0);
		(await watcher.CheckAsync()).Should().BeFalse();

		Move(120, CarSpeed);
		Move(200, 0);

		(await watcher.CheckAsync()).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a restart keeps the cooldown: the same stop is not reported again because the service was switched off and on.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Reset_AfterAReport_ShouldKeepTheCooldown()
	{
		Move(120, CarSpeed);
		Move(200, 0);
		(await watcher.CheckAsync()).Should().BeTrue();
		watcher.Reset();
		Move(120, CarSpeed);
		Move(200, 0);

		(await watcher.CheckAsync()).Should().BeFalse("the report was less than ten minutes ago");

		Move(300, 0);
		(await watcher.CheckAsync()).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a vehicle exit that arrives late, after the stop was reported, does not make the service follow the position
	/// again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ObserveActivity_LateVehicleExitAfterAReport_ShouldKeepTheModeIdle()
	{
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));
		Move(120, CarSpeed);
		var stopped = clock.GetUtcNow();
		Move(30, 0);
		watcher.ObserveActivity(new MotionTransition(MotionActivity.Walking, true, clock.GetUtcNow()));
		(await watcher.CheckAsync()).Should().BeTrue();

		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, false, stopped));

		watcher.DecideMode(null).Should().Be(ParkingTrackingMode.Idle);
	}
	#endregion

	#region Mode Tests
	/// <summary>
	/// Verifies that the mode is idle before anything was seen, active in a vehicle and idle again once the stop was reported.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task DecideMode_VehicleThenReportedStop_ShouldBeIdleActiveIdle()
	{
		var reported = 0;
		watcher.ParkingReported += (_, _) => reported++;
		watcher.DecideMode(null).Should().Be(ParkingTrackingMode.Idle);

		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));

		watcher.IsInVehicle.Should().BeTrue();
		watcher.DecideMode(null).Should().Be(ParkingTrackingMode.Active);

		Move(120, CarSpeed);
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, false, clock.GetUtcNow()));
		watcher.ObserveActivity(new MotionTransition(MotionActivity.Walking, true, clock.GetUtcNow()));
		(await watcher.CheckAsync()).Should().BeTrue();

		reported.Should().Be(1);
		watcher.IsInVehicle.Should().BeFalse();
		watcher.DecideMode(null).Should().Be(ParkingTrackingMode.Idle);
	}

	/// <summary>
	/// Verifies that a wake-up of the low-power fallback keeps the mode active for ten minutes.
	/// </summary>
	[Fact]
	public void DecideMode_WakeUp_ShouldBeActiveForTenMinutes()
	{
		var wokenAt = clock.GetUtcNow();

		watcher.DecideMode(wokenAt).Should().Be(ParkingTrackingMode.Active);

		clock.Advance(ParkingModeRule.LingerAfterDriving);

		watcher.DecideMode(wokenAt).Should().Be(ParkingTrackingMode.Idle);
	}
	#endregion

	#region Run Tests
	/// <summary>
	/// Verifies that the loop finds the stop by itself when time passes, and ends without an
	/// exception when cancelled.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_TimePasses_ShouldHandleTheStopAndEndWhenCancelled()
	{
		var handled = new TaskCompletionSource();
		sender.Send(Arg.Any<HandleParkedCommand>(), Arg.Any<CancellationToken>()).Returns(_ =>
		{
			handled.TrySetResult();
			return Task.FromResult(Result.Success(Notified));
		});
		using var cancellation = new CancellationTokenSource();
		Move(120, CarSpeed);
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, false, clock.GetUtcNow()));
		watcher.ObserveActivity(new MotionTransition(MotionActivity.Walking, true, clock.GetUtcNow()));
		var run = watcher.RunAsync(cancellation.Token);

		clock.Advance(ParkingWatcher.CheckEvery);
		await handled.Task.WaitAsync(TimeSpan.FromSeconds(10));
		await cancellation.CancelAsync();

		await run.WaitAsync(TimeSpan.FromSeconds(10));
		run.IsCompletedSuccessfully.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that an exception of one look is swallowed and the loop goes on with the next look.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Run_LookThrows_ShouldKeepLooking()
	{
		var attempts = 0;
		var recovered = new TaskCompletionSource();
		sender.Send(Arg.Any<HandleParkedCommand>(), Arg.Any<CancellationToken>()).Returns(_ =>
		{
			attempts++;
			recovered.TrySetResult();
			return Task.FromException<Result<ParkedOutcome>>(new InvalidOperationException("boom"));
		});
		using var cancellation = new CancellationTokenSource();
		Move(120, CarSpeed);
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, false, clock.GetUtcNow()));
		watcher.ObserveActivity(new MotionTransition(MotionActivity.Walking, true, clock.GetUtcNow()));
		var run = watcher.RunAsync(cancellation.Token);

		clock.Advance(ParkingWatcher.CheckEvery);
		await recovered.Task.WaitAsync(TimeSpan.FromSeconds(10));
		await cancellation.CancelAsync();

		await run.WaitAsync(TimeSpan.FromSeconds(10));
		attempts.Should().Be(1);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Moves the test phone north at a speed while the clock runs, handing the watcher a fix every 2 seconds.
	/// </summary>
	/// <param name="seconds">How long the phone moves.</param>
	/// <param name="metresPerSecond">The speed; 0 stands still.</param>
	private void Move(int seconds, double metresPerSecond)
	{
		for (var elapsed = 0; elapsed < seconds; elapsed += 2)
		{
			clock.Advance(TimeSpan.FromSeconds(2));
			travelledMetres += metresPerSecond * 2;
			watcher.Observe(new GpsFix(Position, Accuracy, metresPerSecond, clock.GetUtcNow()));
		}
	}
	#endregion
}
