using Microsoft.Extensions.Time.Testing;
using ParkingTracker.Application.Features.ParkingDetection.Commands.HandleDroveAway;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects.Motion;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

namespace ParkingTracker.Application.Tests.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="DetectionDiagnostics"/>: it records nothing while switched off, drops the oldest event beyond
///              500, is emptied when switched off, rounds distances to 10 m, tells the screen of each change, and holds no position:
///              neither the event type nor the recording methods can carry one.
/// </summary>
public sealed class DetectionDiagnosticsTests
{
	#region Fields
	/// <summary>
	/// The fake clock that gives the moment of each event.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero));
	#endregion

	#region Switch Tests
	/// <summary>
	/// Verifies that a new buffer is switched off and records nothing.
	/// </summary>
	[Fact]
	public void Record_SwitchedOff_ShouldKeepNothing()
	{
		var diagnostics = new DetectionDiagnostics(clock);

		diagnostics.RecordTripConfirmed();

		diagnostics.IsEnabled.Should().BeFalse();
		diagnostics.Snapshot().Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that switching off empties the buffer and that recording starts from nothing when it is switched on again.
	/// </summary>
	[Fact]
	public void SetEnabled_Off_ShouldEmptyTheBuffer()
	{
		var diagnostics = new DetectionDiagnostics(clock);
		diagnostics.SetEnabled(true);
		diagnostics.RecordTripConfirmed();

		diagnostics.SetEnabled(false);
		diagnostics.SetEnabled(true);

		diagnostics.Snapshot().Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that clearing keeps the switch on.
	/// </summary>
	[Fact]
	public void Clear_WhenOn_ShouldEmptyTheBufferAndStayOn()
	{
		var diagnostics = new DetectionDiagnostics(clock);
		diagnostics.SetEnabled(true);
		diagnostics.RecordTripConfirmed();

		diagnostics.Clear();

		diagnostics.Snapshot().Should().BeEmpty();
		diagnostics.IsEnabled.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the screen is told of each recorded event, of a switch and of a clear, and of nothing while switched off.
	/// </summary>
	[Fact]
	public void Changed_RecordSwitchAndClear_ShouldBeRaisedForEach()
	{
		var diagnostics = new DetectionDiagnostics(clock);
		var raised = 0;
		diagnostics.Changed += (_, _) => raised++;

		diagnostics.RecordTripConfirmed();
		raised.Should().Be(0);
		diagnostics.SetEnabled(true);
		diagnostics.RecordTripConfirmed();
		diagnostics.Clear();

		raised.Should().Be(3);
	}
	#endregion

	#region Bound Tests
	/// <summary>
	/// Verifies that the buffer keeps the newest 500 events and drops the oldest ones, however many arrive.
	/// </summary>
	[Fact]
	public void Record_BeyondTheCapacity_ShouldKeepTheNewestEvents()
	{
		var diagnostics = new DetectionDiagnostics(clock);
		diagnostics.SetEnabled(true);

		for (var index = 0; index < DetectionDiagnostics.Capacity + 25; index++)
		{
			clock.Advance(TimeSpan.FromSeconds(1));
			diagnostics.RecordVehicleKind(VehicleKind.Car, index * 10);
		}

		var kept = diagnostics.Snapshot();
		kept.Should().HaveCount(DetectionDiagnostics.Capacity);
		kept[0].Metres.Should().Be(250);
		kept[^1].Metres.Should().Be((DetectionDiagnostics.Capacity + 24) * 10);
		kept.Should().BeInAscendingOrder(entry => entry.Time);
	}

	/// <summary>
	/// Verifies that a snapshot is a copy: events recorded afterwards do not change it.
	/// </summary>
	[Fact]
	public void Snapshot_AfterAnotherRecord_ShouldNotChange()
	{
		var diagnostics = new DetectionDiagnostics(clock);
		diagnostics.SetEnabled(true);
		diagnostics.RecordTripConfirmed();
		var copy = diagnostics.Snapshot();

		diagnostics.RecordRideEnded();

		copy.Should().ContainSingle();
	}
	#endregion

	#region Content Tests
	/// <summary>
	/// Verifies the rounding of a distance to 10 m.
	/// </summary>
	/// <param name="metres">The measured distance.</param>
	/// <param name="expected">The distance that is kept.</param>
	[Theory]
	[InlineData(0, 0)]
	[InlineData(4.9, 0)]
	[InlineData(5, 10)]
	[InlineData(803.2, 800)]
	[InlineData(1_234.5, 1_230)]
	public void RoundMetres_AnyDistance_ShouldRoundToTenMetres(double metres, int expected)
	{
		DetectionDiagnostics.RoundMetres(metres).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that every kind of record keeps codes, the time of the clock and a rounded distance only.
	/// </summary>
	[Fact]
	public void Record_EveryKind_ShouldKeepCodesTheTimeAndARoundedDistance()
	{
		var diagnostics = new DetectionDiagnostics(clock);
		diagnostics.SetEnabled(true);

		diagnostics.RecordStateChange(MobilityState.Walking, MobilityState.Starting);
		diagnostics.RecordTransition(new MotionTransition(MotionActivity.InVehicle, true, clock.GetUtcNow()));
		diagnostics.RecordMode(ParkingTrackingMode.Active);
		diagnostics.RecordTripConfirmed();
		diagnostics.RecordVehicleKind(VehicleKind.Other, 803.2);
		diagnostics.RecordParkingFound();
		diagnostics.RecordRideEnded();
		diagnostics.RecordDepartureSuppressed();
		diagnostics.RecordDepartureAnswered(DroveAwayOutcome.OnScreen);

		var kept = diagnostics.Snapshot();
		kept.Select(entry => entry.Kind).Should().Equal(
			DetectionEventKind.StateChanged,
			DetectionEventKind.ActivityTransition,
			DetectionEventKind.ModeChanged,
			DetectionEventKind.TripConfirmed,
			DetectionEventKind.VehicleKindDecided,
			DetectionEventKind.ParkingFound,
			DetectionEventKind.RideEnded,
			DetectionEventKind.DepartureSuppressed,
			DetectionEventKind.DepartureAnswered);
		kept[0].Should().Be(new DetectionEvent(clock.GetUtcNow(), DetectionEventKind.StateChanged, "Starting", "Walking", null));
		kept[1].Should().Be(new DetectionEvent(clock.GetUtcNow(), DetectionEventKind.ActivityTransition, "InVehicle", "Entered", null));
		kept[4].Metres.Should().Be(800);
		kept[8].Subject.Should().Be("OnScreen");
	}

	/// <summary>
	/// Verifies that an event cannot carry a position: its members are a time, a kind, two codes and a whole number of metres.
	/// </summary>
	[Fact]
	public void DetectionEvent_Members_ShouldHoldNoPosition()
	{
		var types = typeof(DetectionEvent).GetProperties().Select(property => property.PropertyType).ToHashSet();

		types.Should().BeSubsetOf([typeof(DateTimeOffset), typeof(DetectionEventKind), typeof(string), typeof(int?)]);
		typeof(DetectionDiagnostics).GetMethods().SelectMany(method => method.GetParameters()).Select(parameter => parameter.ParameterType)
			.Should().NotContain([typeof(GpsFix), typeof(GeoPoint)]);
	}
	#endregion
}
