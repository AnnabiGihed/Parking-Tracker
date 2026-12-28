using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

namespace ParkingTracker.Application.Tests.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="ReminderAlarmGuard"/>: a reminder is silent only when the saved car is read and is gone or was
///              parked later. After a later parking, a timer reminder still shows while a timer is saved.
/// </summary>
public sealed class ReminderAlarmGuardTests
{
	#region Static Instances
	/// <summary>
	/// When the car of the reminder was parked.
	/// </summary>
	private static readonly DateTimeOffset Parked = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);
	#endregion

	#region Fields
	/// <summary>
	/// The settings substitute that holds the car.
	/// </summary>
	private readonly ISettingsStore settings = Substitute.For<ISettingsStore>();

	/// <summary>
	/// The clock that times the wait.
	/// </summary>
	private readonly FakeTimeProvider clock = new(Parked);

	/// <summary>
	/// The guard under test.
	/// </summary>
	private readonly ReminderAlarmGuard guard;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ReminderAlarmGuardTests"/> class.
	/// </summary>
	public ReminderAlarmGuardTests()
	{
		guard = new ReminderAlarmGuard(settings, clock, NullLogger<ReminderAlarmGuard>.Instance);
	}
	#endregion

	#region Show Tests
	/// <summary>
	/// Verifies that a reminder about no car, or of an earlier version, shows without reading the car.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ShouldShow_NoCarTime_ShouldShowWithoutReading()
	{
		(await guard.ShouldShowAsync(null, ReminderGroup.Timer)).Should().BeTrue();

		await settings.DidNotReceive().GetParkingAsync();
	}

	/// <summary>
	/// Verifies that the reminder of the saved car shows, also when the server keeps its time less exactly.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ShouldShow_SameCar_ShouldShow()
	{
		settings.GetParkingAsync().Returns(new SavedParking(Car(Parked.AddTicks(9)), null));

		(await guard.ShouldShowAsync(Parked, ReminderGroup.Timer)).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the reminder is silent when no car is saved any more.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ShouldShow_NoCar_ShouldStaySilent()
	{
		(await guard.ShouldShowAsync(Parked, ReminderGroup.Timer)).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the reminder is silent when a car parked later is saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ShouldShow_OtherCar_ShouldStaySilent()
	{
		settings.GetParkingAsync().Returns(new SavedParking(Car(Parked.AddMinutes(30)), null));

		(await guard.ShouldShowAsync(Parked, ReminderGroup.Timer)).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that after a later parking that kept a timer, the timer reminder shows and the paid-hours alert does not.
	/// </summary>
	/// <param name="group">The group of the reminder.</param>
	/// <param name="shown">Whether it shows.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(ReminderGroup.Timer, true)]
	[InlineData(ReminderGroup.PaidHours, false)]
	public async Task ShouldShow_NewerCarWithATimer_ShouldShowTheTimerReminderOnly(ReminderGroup group, bool shown)
	{
		settings.GetParkingAsync().Returns(new SavedParking(Car(Parked.AddMinutes(30)), new ParkingTimer(Parked.AddHours(2), 120)));

		(await guard.ShouldShowAsync(Parked, group)).Should().Be(shown);
	}

	/// <summary>
	/// Verifies that a timer reminder is silent without a car, although a timer is still held.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ShouldShow_NoCarWithATimer_ShouldStaySilent()
	{
		settings.GetParkingAsync().Returns(new SavedParking(null, new ParkingTimer(Parked.AddHours(2), 120)));

		(await guard.ShouldShowAsync(Parked, ReminderGroup.Timer)).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the reminder shows when the server still holds an earlier car: the one of the alarm may not have reached it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ShouldShow_OlderCar_ShouldShow()
	{
		settings.GetParkingAsync().Returns(new SavedParking(Car(Parked.AddMinutes(-30)), null));

		(await guard.ShouldShowAsync(Parked, ReminderGroup.Timer)).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that without a connection, when the car cannot be read, the reminder shows.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ShouldShow_NoConnection_ShouldShow()
	{
		settings.GetParkingAsync().ThrowsAsync(new SavedDataUnreadableException("Offline", "Account.Offline", isTemporary: true));

		(await guard.ShouldShowAsync(Parked, ReminderGroup.Timer)).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a read that takes longer than 5 seconds is given up and the reminder shows.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ShouldShow_SlowServer_ShouldShowAfterFiveSeconds()
	{
		settings.GetParkingAsync().Returns(new TaskCompletionSource<SavedParking>().Task);

		var answer = guard.ShouldShowAsync(Parked, ReminderGroup.Timer);
		answer.IsCompleted.Should().BeFalse();
		clock.Advance(TimeSpan.FromSeconds(5));

		(await answer).Should().BeTrue();
	}
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Builds a car.
	/// </summary>
	/// <param name="time">When it was parked.</param>
	/// <returns>The car.</returns>
	private static ParkedCar Car(DateTimeOffset time) => new(new GeoPoint(50.84, 4.35), time, "Paid", "Rue");
	#endregion
}
