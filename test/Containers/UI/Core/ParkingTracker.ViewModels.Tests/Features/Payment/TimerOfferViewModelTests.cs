using NSubstitute;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.ViewModels.Features.Payment;
using ParkingTracker.ViewModels.Features.SpotCheck;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.ViewModels.Tests.Features.Payment;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 01-2027
/// Purpose     : Unit tests for <see cref="TimerOfferViewModel"/>: the timer is offered once after a payment application was opened, never
///              while a timer runs, and never starts by itself.
/// </summary>
public sealed class TimerOfferViewModelTests : IDisposable
{
	#region Fields
	/// <summary>
	/// The view models and the substitutes of the ports.
	/// </summary>
	private readonly UiFixture fixture = new();

	/// <summary>
	/// The sheet with the payment buttons.
	/// </summary>
	private readonly SpotDetailsViewModel details;

	/// <summary>
	/// The view model under test.
	/// </summary>
	private readonly TimerOfferViewModel offer;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="TimerOfferViewModelTests"/> class.
	/// </summary>
	public TimerOfferViewModelTests()
	{
		details = fixture.Details;
		offer = fixture.TimerOffer;
	}
	#endregion

	#region Test Infrastructure
	/// <inheritdoc />
	public void Dispose() => fixture.Dispose();
	#endregion

	#region Return Tests
	/// <summary>
	/// Verifies that a return without an opened payment application offers nothing.
	/// </summary>
	[Fact]
	public void HandleReturn_NoPaymentAppOpened_ShouldOfferNothing()
	{
		offer.HandleReturn();

		offer.IsOpen.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the return closes the spot details and offers the timer without starting it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HandleReturn_PaymentAppOpened_ShouldReplaceTheDetailsAndStartNothing()
	{
		fixture.AnswerChecks(UiFixture.InZone(Verdict.Pay));
		await fixture.Spot.HandleMapClickAsync(UiFixture.Here);
		details.Open().Should().BeTrue();
		offer.ExpectReturn();

		offer.HandleReturn();

		offer.IsOpen.Should().BeTrue();
		details.IsOpen.Should().BeFalse();
		fixture.Car.Timer.Should().BeNull();
	}

	/// <summary>
	/// Verifies that no timer is offered while one runs, and that the return is used up.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HandleReturn_TimerRuns_ShouldOfferNothing()
	{
		await fixture.Car.ApplyTimerAsync(ParkingTimer.StartingAt(60, UiFixture.Start));
		offer.ExpectReturn();

		offer.HandleReturn();
		fixture.Clock.Advance(TimeSpan.FromHours(2));
		offer.HandleReturn();

		offer.IsOpen.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a timer that is over does not stand in the way of the offer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HandleReturn_TimerIsOver_ShouldOfferTheTimer()
	{
		await fixture.Car.ApplyTimerAsync(ParkingTimer.StartingAt(60, UiFixture.Start));
		fixture.Clock.Advance(TimeSpan.FromHours(2));
		offer.ExpectReturn();

		offer.HandleReturn();

		offer.IsOpen.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that nothing is offered over a timer sheet that is open already.
	/// </summary>
	[Fact]
	public void HandleReturn_TimerSheetIsOpen_ShouldOfferNothing()
	{
		fixture.Car.OpenTimerSheet();
		offer.ExpectReturn();

		offer.HandleReturn();

		offer.IsOpen.Should().BeFalse();
		fixture.Car.IsOpen.Should().BeTrue();
	}
	#endregion

	#region Answer Tests
	/// <summary>
	/// Verifies that accepting opens the timer sheet and still starts no timer.
	/// </summary>
	[Fact]
	public void Accept_Offered_ShouldOpenTheTimerSheetAndStartNothing()
	{
		offer.ExpectReturn();
		offer.HandleReturn();

		offer.Accept();

		offer.IsOpen.Should().BeFalse();
		fixture.Car.IsOpen.Should().BeTrue();
		fixture.Car.Timer.Should().BeNull();
		_ = fixture.Alarms.DidNotReceive().ScheduleAsync(Arg.Any<IReadOnlyList<ReminderAlarm>>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that refusing closes the offer, opens nothing and does not ask again at the next return.
	/// </summary>
	[Fact]
	public void Close_Offered_ShouldNotAskAgain()
	{
		offer.ExpectReturn();
		offer.HandleReturn();

		offer.Close();
		offer.HandleReturn();

		offer.IsOpen.Should().BeFalse();
		fixture.Car.IsOpen.Should().BeFalse();
		fixture.Car.Timer.Should().BeNull();
	}
	#endregion
}
