using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.ParkingDetection.Commands.HandleDroveAway;
using ParkingTracker.Application.Features.ParkingDetection.Commands.HandleParked;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Tests.Features.ParkingDetection.TestDoubles;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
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
///              trip, the loop looks by itself and ends when cancelled, and a drive away from the saved car is put to the handler
///              after an in-vehicle transition and a fix, again with each new fix until it ended the parked state, never twice for
///              the same transition once it did, and announced to the screen only when the app is on it.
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
	/// The saved settings the watcher reads the car from; no car is saved unless a test saves one.
	/// </summary>
	private readonly ISettingsStore settings = Substitute.For<ISettingsStore>();

	/// <summary>
	/// The diagnostics buffer, switched on, so that the tests can read what the watcher recorded.
	/// </summary>
	private readonly DetectionDiagnostics diagnostics;

	/// <summary>
	/// What the watcher writes to the log.
	/// </summary>
	private readonly RecordingLogger<ParkingWatcher> log = new();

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
		sender.Send(Arg.Any<HandleDroveAwayCommand>(), Arg.Any<CancellationToken>()).Returns(Result.Success(DroveAwayOutcome.StillParked));
		var services = new ServiceCollection();
		services.AddScoped(_ => sender);
		provider = services.BuildServiceProvider(validateScopes: true);
		diagnostics = new DetectionDiagnostics(clock);
		diagnostics.SetEnabled(true);
		watcher = new ParkingWatcher(provider.GetRequiredService<IServiceScopeFactory>(), clock, log, settings, diagnostics);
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
	/// Verifies that the stop carries the vehicle of the trip and when the driver got in, both read before the trip is forgotten.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_TripOfAnUnclassifiedVehicle_ShouldSendTheVehicleAndTheEntry()
	{
		var entered = clock.GetUtcNow();
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, entered));
		Move(120, CarSpeed);
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, false, clock.GetUtcNow()));
		Move(200, 0);

		await watcher.CheckAsync();

		await sender.Received(1).Send(Arg.Is<HandleParkedCommand>(sent => sent.Vehicle == VehicleKind.Unknown && sent.VehicleEnteredAt == entered), Arg.Any<CancellationToken>());
	}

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
		await sender.Received(1).Send(Arg.Is<HandleParkedCommand>(sent => sent == new HandleParkedCommand(car.Latitude, car.Longitude, Accuracy, null, sent.Vehicle, sent.VehicleEnteredAt)), Arg.Any<CancellationToken>());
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
		var kept = new ParkingWatcher(provider.GetRequiredService<IServiceScopeFactory>(), clock, NullLogger<ParkingWatcher>.Instance, settings, diagnostics);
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
		await sender.Received(1).Send(Arg.Is<HandleParkedCommand>(sent => sent == new HandleParkedCommand(car.Latitude, car.Longitude, Accuracy, null, sent.Vehicle, sent.VehicleEnteredAt)), Arg.Any<CancellationToken>());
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

	#region Departure Tests
	/// <summary>
	/// Verifies that an in-vehicle transition followed by a fix puts the drive to the handler with what the detector knows.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_VehicleEnterThenFix_ShouldSendTheDepartureCommand()
	{
		var entered = clock.GetUtcNow();
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, entered));
		Move(60, CarSpeed);

		await watcher.CheckAsync();

		await sender.Received(1).Send(
			Arg.Is<HandleDroveAwayCommand>(command => command.VehicleEnteredAt == entered && command.LastGoodFix != null && command.LastVehicleFix != null),
			Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the exit from the vehicle reaches the handler, which needs it to tell a walk after the exit from a drive.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_VehicleEnterThenExit_ShouldPassTheExitToTheDepartureCommand()
	{
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));
		Move(10, CarSpeed);
		var exited = clock.GetUtcNow();
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, false, exited));
		Move(10, 0);

		await watcher.CheckAsync();

		await sender.Received().Send(Arg.Is<HandleDroveAwayCommand>(command => command.VehicleExitedAt == exited), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that nothing is asked before a fix came after the transition, or without a transition.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_NoVehicleEnterOrNoFixAfterIt_ShouldNotSendTheDepartureCommand()
	{
		Move(60, CarSpeed);
		await watcher.CheckAsync();
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));

		await watcher.CheckAsync();

		await sender.DidNotReceiveWithAnyArgs().Send(default(HandleDroveAwayCommand)!, default);
	}

	/// <summary>
	/// Verifies that the same fix is not put to the handler twice, and that a new fix is while the parked state has not ended.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_NotYetLeft_ShouldAskAgainOnlyWithANewFix()
	{
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));
		Move(10, 0);
		await watcher.CheckAsync();
		await watcher.CheckAsync();
		await sender.Received(1).Send(Arg.Any<HandleDroveAwayCommand>(), Arg.Any<CancellationToken>());

		Move(10, CarSpeed);
		await watcher.CheckAsync();

		await sender.Received(2).Send(Arg.Any<HandleDroveAwayCommand>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that once the parked state ended for a transition it is not asked again, even with new fixes.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_ParkedStateEnded_ShouldNotAskAgainForTheSameEnter()
	{
		sender.Send(Arg.Any<HandleDroveAwayCommand>(), Arg.Any<CancellationToken>()).Returns(Result.Success(DroveAwayOutcome.Notified));
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));
		Move(20, CarSpeed);
		await watcher.CheckAsync();

		Move(20, CarSpeed);
		await watcher.CheckAsync();

		await sender.Received(1).Send(Arg.Any<HandleDroveAwayCommand>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a new in-vehicle transition is asked about again after the parked state ended for the previous one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_NewVehicleEnterAfterAnEndedParkedState_ShouldAskAgain()
	{
		sender.Send(Arg.Any<HandleDroveAwayCommand>(), Arg.Any<CancellationToken>()).Returns(Result.Success(DroveAwayOutcome.Notified));
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));
		Move(20, CarSpeed);
		await watcher.CheckAsync();
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, false, clock.GetUtcNow()));
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow().AddSeconds(1)));
		Move(20, CarSpeed);

		await watcher.CheckAsync();

		await sender.Received(2).Send(Arg.Any<HandleDroveAwayCommand>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the screen is told only when the handler left the telling to it.
	/// </summary>
	/// <param name="outcome">What the handler did.</param>
	/// <param name="expectedRaised">Whether the event of the screen is expected.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(DroveAwayOutcome.OnScreen, true)]
	[InlineData(DroveAwayOutcome.Notified, false)]
	[InlineData(DroveAwayOutcome.StillParked, false)]
	public async Task Check_Departure_ShouldRaiseDroveAwayOnScreenOnlyOnScreen(DroveAwayOutcome outcome, bool expectedRaised)
	{
		sender.Send(Arg.Any<HandleDroveAwayCommand>(), Arg.Any<CancellationToken>()).Returns(Result.Success(outcome));
		var raised = 0;
		watcher.DroveAwayOnScreen += (_, _) => raised++;
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));
		Move(20, CarSpeed);

		await watcher.CheckAsync();

		raised.Should().Be(expectedRaised ? 1 : 0);
	}

	/// <summary>
	/// Verifies that a failed command is not a reason to stop the look and is asked again with the next fix.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_DepartureCommandFails_ShouldNotThrowAndAskAgainWithANewFix()
	{
		sender.Send(Arg.Any<HandleDroveAwayCommand>(), Arg.Any<CancellationToken>()).Returns(Result.Failure<DroveAwayOutcome>(new Error("Test.Down", "down")));
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));
		Move(20, CarSpeed);
		await watcher.CheckAsync();

		Move(20, CarSpeed);
		await watcher.CheckAsync();

		await sender.Received(2).Send(Arg.Any<HandleDroveAwayCommand>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a departure question that throws is logged and the look still finds and sends the parking of the same trip.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_DepartureCommandThrows_ShouldStillSendTheParking()
	{
		sender.Send(Arg.Any<HandleDroveAwayCommand>(), Arg.Any<CancellationToken>())
			.Returns(_ => Task.FromException<Result<DroveAwayOutcome>>(new InvalidOperationException("Settings store down")));
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));
		Move(120, CarSpeed);
		Move(200, 0);
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, false, clock.GetUtcNow()));
		watcher.ObserveActivity(new MotionTransition(MotionActivity.Walking, true, clock.GetUtcNow()));

		var found = await watcher.CheckAsync();

		found.Should().BeTrue();
		await sender.Received(1).Send(Arg.Any<HandleParkedCommand>(), Arg.Any<CancellationToken>());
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

	#region Mobility Tests
	/// <summary>
	/// Verifies that boarding a bus far from the saved car does not put the question whether the user drove away: the false "You
	/// drove away" of the first version of the departure rule.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_BusBoardedFarFromTheCar_ShouldNotAskWhetherTheUserDroveAway()
	{
		SaveCarAtTheOrigin();
		travelledMetres = 1_000;
		Move(10, 0);
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));
		Move(60, CarSpeed);

		await watcher.CheckAsync();
		Move(20, CarSpeed);
		await watcher.CheckAsync();

		await sender.DidNotReceiveWithAnyArgs().Send(default(HandleDroveAwayCommand)!, default);
		diagnostics.Snapshot().Should().Contain(entry => entry.Kind == DetectionEventKind.VehicleKindDecided && entry.Subject == nameof(VehicleKind.Other));
		diagnostics.Snapshot().Count(entry => entry.Kind == DetectionEventKind.DepartureSuppressed).Should().Be(1);
	}

	/// <summary>
	/// Verifies that boarding at the saved car is still put to the departure question.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_BoardedAtTheCar_ShouldAskWhetherTheUserDroveAway()
	{
		SaveCarAtTheOrigin();
		Move(10, 0);
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));
		Move(60, CarSpeed);

		await watcher.CheckAsync();

		await sender.Received(1).Send(Arg.Any<HandleDroveAwayCommand>(), Arg.Any<CancellationToken>());
		diagnostics.Snapshot().Should().Contain(entry => entry.Kind == DetectionEventKind.VehicleKindDecided && entry.Subject == nameof(VehicleKind.Car));
	}

	/// <summary>
	/// Verifies that a stop at the end of a bus ride saves nothing, is acknowledged so that the service stops following the position,
	/// and leaves the car that was saved before in place.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_RideInAnotherVehicleEndsWithAStop_ShouldSaveNothingAndStayParked()
	{
		SaveCarAtTheOrigin();
		var states = new List<MobilityState>();
		watcher.StateChanged += (_, e) => states.Add(e.To);
		var reported = 0;
		watcher.ParkingReported += (_, _) => reported++;
		travelledMetres = 1_000;
		Move(10, 0);
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));
		Move(120, CarSpeed);
		await watcher.CheckAsync();
		Move(200, 0);
		LeaveTheVehicleAndWalk();

		var found = await watcher.CheckAsync();

		found.Should().BeFalse();
		reported.Should().Be(1);
		await sender.DidNotReceiveWithAnyArgs().Send(default(HandleParkedCommand)!, default);
		states.Should().Contain(MobilityState.Riding);
		watcher.State.Should().Be(MobilityState.Parked);
		diagnostics.Snapshot().Should().Contain(entry => entry.Kind == DetectionEventKind.RideEnded);
		watcher.DecideMode(null).Should().Be(ParkingTrackingMode.Idle);
	}

	/// <summary>
	/// Verifies that a trip made at the saved car is still found and saved, and that the state goes through the whole story.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_CarTripFromTheSavedCar_ShouldSaveTheParkingAndRaiseEachState()
	{
		SaveCarAtTheOrigin();
		var raised = new List<MobilityStateChangedEventArgs>();
		watcher.StateChanged += (_, e) => raised.Add(e);
		await watcher.CheckAsync();
		Move(10, 0);
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));
		Move(120, CarSpeed);
		await watcher.CheckAsync();
		Move(200, 0);
		LeaveTheVehicleAndWalk();

		var found = await watcher.CheckAsync();

		found.Should().BeTrue();
		raised.Select(change => change.To).Should().Equal(MobilityState.Parked, MobilityState.Starting, MobilityState.Driving, MobilityState.Parked);
		raised[0].From.Should().Be(MobilityState.Unknown);
		raised[0].Trigger.Should().Be(MobilityTrigger.Look);
		raised[1].Trigger.Should().Be(MobilityTrigger.Transition);
		await sender.Received(1).Send(Arg.Any<HandleParkedCommand>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that without a saved car the vehicle stays unknown and a trip is treated as the car, as before.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_NoSavedCar_ShouldTreatTheTripAsTheCar()
	{
		travelledMetres = 1_000;
		Move(10, 0);
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));
		Move(120, CarSpeed);
		await watcher.CheckAsync();

		watcher.State.Should().Be(MobilityState.Driving);
		Move(200, 0);
		LeaveTheVehicleAndWalk();
		(await watcher.CheckAsync()).Should().BeTrue();
		await sender.Received(1).Send(Arg.Any<HandleParkedCommand>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a saved car that cannot be read is logged and treated as no car, so that the look goes on.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_SavedCarCannotBeRead_ShouldGoOnAndLogIt()
	{
		settings.GetCarAsync().Returns(Task.FromException<ParkedCar?>(new IOException("store down")));
		Move(120, CarSpeed);
		Move(200, 0);
		LeaveTheVehicleAndWalk();

		var found = await watcher.CheckAsync();

		found.Should().BeTrue();
		log.Messages.Should().Contain(message => message.Contains("Reading the saved car failed", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a reset puts the state back to unknown and forgets the vehicle of the trip.
	/// </summary>
	[Fact]
	public void Reset_AfterEvidence_ShouldRaiseUnknown()
	{
		var raised = new List<MobilityStateChangedEventArgs>();
		Move(10, 0);
		watcher.StateChanged += (_, e) => raised.Add(e);

		watcher.Reset();

		watcher.State.Should().Be(MobilityState.Unknown);
		raised.Should().ContainSingle().Which.Trigger.Should().Be(MobilityTrigger.Reset);
	}

	/// <summary>
	/// Verifies that neither the log nor the diagnostics buffer holds any part of a position, after a whole trip and its stop.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_WholeTrip_ShouldPutNoCoordinateInTheLogOrTheBuffer()
	{
		SaveCarAtTheOrigin();
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));
		Move(120, CarSpeed);
		await watcher.CheckAsync();
		Move(200, 0);
		LeaveTheVehicleAndWalk();
		await watcher.CheckAsync();
		watcher.NoteAppliedMode(ParkingTrackingMode.Active, "test");

		var everything = string.Join('\n', log.Messages.Concat(diagnostics.Snapshot().Select(entry => entry.ToString())));

		everything.Should().NotBeEmpty();
		everything.Should().NotContain(Origin.Latitude.ToString("0.00", CultureInfo.InvariantCulture));
		everything.Should().NotContain(Origin.Longitude.ToString("0.00", CultureInfo.InvariantCulture));
		log.Messages.Should().Contain(message => message.StartsWith("Parking found", StringComparison.Ordinal));
	}
	#endregion

	#region Car Park Tests
	/// <summary>
	/// Verifies that the command carries the last fix before the signal was lost, and that the screen gets the place that was saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Check_SignalLostWhileDriving_ShouldPassTheLastFixAndTellTheSavedPlace()
	{
		Move(120, CarSpeed);
		var loss = new GpsFix(Position, Accuracy, CarSpeed, clock.GetUtcNow());
		sender.Send(Arg.Any<HandleParkedCommand>(), Arg.Any<CancellationToken>()).Returns(Result.Success(new ParkedOutcome("Paid parking", ParkedDelivery.OnScreen, new CarParkGuess(loss, "Centre"))));
		ParkedOnScreenEventArgs? shown = null;
		watcher.ParkedOnScreen += (_, e) => shown = e;
		clock.Advance(TimeSpan.FromMinutes(4));
		Move(30, 1.4);
		Move(200, 0);

		(await watcher.CheckAsync()).Should().BeTrue();

		await sender.Received(1).Send(Arg.Is<HandleParkedCommand>(command => command.LastFixBeforeLoss == loss), Arg.Any<CancellationToken>());
		shown!.Point.Should().Be(loss.Point);
		shown.CarPark!.Name.Should().Be("Centre");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells the watcher that the user left the vehicle and walks, which the activity path of the detector needs to find a stop.
	/// </summary>
	private void LeaveTheVehicleAndWalk()
	{
		watcher.ObserveActivity(new MotionTransition(MotionActivity.InVehicle, false, clock.GetUtcNow()));
		watcher.ObserveActivity(new MotionTransition(MotionActivity.Walking, true, clock.GetUtcNow()));
	}

	/// <summary>
	/// Saves a car at the origin of the trip, an hour before the clock, in the settings the watcher reads.
	/// </summary>
	private void SaveCarAtTheOrigin()
	{
		var car = new ParkedCar(Origin, clock.GetUtcNow().AddHours(-1), "Paid parking", string.Empty);
		settings.GetCarAsync().Returns(Task.FromResult<ParkedCar?>(car));
	}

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
