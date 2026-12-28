using NSubstitute;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Shell;
using ParkingTracker.ViewModels.Resources;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.Car;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for the Car tab and the parked message of a shared car: the second person's answer of the server, and a car that was
///              swapped while it was being cleared.
/// </summary>
public sealed class CarViewModelSharedCarTests
{
	#region Static Instances
	/// <summary>
	/// The parked car.
	/// </summary>
	private static readonly ParkedCar Car = new(UiFixture.Here, UiFixture.Start, string.Empty, string.Empty);
	#endregion

	#region Answer Tests
	/// <summary>
	/// Verifies that the second person's Car tab shows what the server says, without keeping it, and runs no check of its own.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Load_Member_ShouldShowTheAnswerAndStoreNothing()
	{
		using var ui = Member();
		ui.ShareClient.GetAnswerAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new CarAnswer(Car.Time, Verdict.Free, null, null, ["ReservedSpaceNearby"])));

		await ui.Car.LoadAsync();

		ui.Car.AppSaid.Should().Contain("Free here").And.NotContain("card");
		ui.Car.SharedDetailText.Should().Contain("reserved space").And.NotContain("card");
		await ui.Settings.DidNotReceiveWithAnyArgs().SaveCarAsync(default!);
		await ui.Sender.DidNotReceive().Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that without an answer the tab says it could not check, never free.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Load_MemberWithoutAnAnswer_ShouldSayItCouldNotCheck()
	{
		using var ui = Member();

		await ui.Car.LoadAsync();

		ui.Car.SharedDetailText.Should().Contain("Could not check the shared car");
		ui.Car.AppSaid.Should().NotContain("Free");
	}

	/// <summary>
	/// Verifies that the message of a car parked while the app is on screen runs no check with the second person's card.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Respond_Member_ShouldNotCheckWithTheOwnCard()
	{
		using var ui = Member();
		using var tabs = new ShellViewModel(ui.BackNavigation);
		var responder = new ParkedOnScreenResponder(ui.Toast, ui.Car, ui.Spot, ui.SpaceChoice, tabs, ui.Decider);

		await responder.RespondAsync(new ParkedOnScreenEventArgs("Paid parking", UiFixture.Here, 6));

		await ui.Sender.DidNotReceive().Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}
	#endregion

	#region Side Never Read Tests
	/// <summary>
	/// Verifies that with the side never read, a car saved by hand is not stored as free when only the own card makes it so.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	/// <param name="verdict">The verdict of the own card.</param>
	/// <param name="code">Its reason.</param>
	/// <param name="stored">A part of the headline stored.</param>
	[Theory]
	[InlineData(Verdict.Free, ReasonCode.WholeStreet, "verify")]
	[InlineData(Verdict.Pay, ReasonCode.PayZone, "")]
	public async Task SaveHere_SideNeverRead_ShouldNotStoreFreeByTheCard(Verdict verdict, ReasonCode code, string stored)
	{
		using var ui = SideNeverRead();
		ui.AnswerChecks(SpotDecision.Create(verdict, DecisionReason.Of(code, ReasonArgument.Raw("a"), ReasonArgument.Raw("b"))));
		await ui.Spot.HandleMapClickAsync(UiFixture.Here);

		var saved = await ui.Car.SaveHereAsync();

		saved.Should().BeTrue();
		await ui.Settings.Received(1).SaveCarAsync(Arg.Is<ParkedCar>(car => car.Status.Contains(stored, StringComparison.Ordinal) && !car.Status.Contains("Free", StringComparison.Ordinal)));
	}

	/// <summary>
	/// Verifies that with the side never read, the Car tab does not show a restored car as free when only the own card makes it so.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Load_SideNeverReadFreeByTheCard_ShouldNotShowItAsFree()
	{
		using var ui = SideNeverRead();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.WholeStreet, ReasonArgument.Raw("a"))));

		await ui.Car.LoadAsync();

		ui.Car.AppSaid.Should().NotContain("Free");
		ui.Car.SharedDetailText.Should().NotContain("shared");
	}

	/// <summary>
	/// Verifies that a change lost while no screen listened is said at the next opening.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Load_DropNobodySaw_ShouldSayIt()
	{
		using var ui = new UiFixture();
		ui.Shares.TakeDroppedChange().Returns(true);

		await ui.Car.LoadAsync();

		ui.Toast.Message.Should().Be(CarShareTexts.ChangeDropped);
	}
	#endregion

	#region Forget Tests
	/// <summary>
	/// Verifies that a phone that learns during "I left" that it is the second person's clears nothing on the screen.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Forget_SideLearnedMemberMeanwhile_ShouldKeepTheCar()
	{
		using var ui = new UiFixture(settings => settings.GetCarAsync().Returns(Car));
		await ui.Car.LoadAsync();
		ui.Settings.LeaveCarAsync(Arg.Any<ParkedCar>()).Returns(_ =>
		{
			ui.Shares.Current.Returns(new CarShareStatus(CarShareRole.Member, null, null, "key"));
			return CarLeaveOutcome.AlreadyGone;
		});
		ui.Alarms.ClearReceivedCalls();

		await ui.Car.ForgetAsync();

		ui.Car.Car.Should().NotBeNull();
		ui.Toast.Message.Should().BeNullOrEmpty();
		await ui.Alarms.DidNotReceive().CancelAsync(ReminderGroup.Timer, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that when the car is swapped while it is being cleared, nothing is said to be cleared and no undo is offered.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Forget_CarSwappedMeanwhile_ShouldSayNothingAndKeepItsAlarms()
	{
		using var ui = new UiFixture(settings => settings.GetCarAsync().Returns(Car));
		await ui.Car.LoadAsync();
		ui.Settings.LeaveCarAsync(Arg.Any<ParkedCar>()).Returns(_ =>
		{
			ui.Shares.RoleChanged += Raise.Event();
			return CarLeaveOutcome.AlreadyGone;
		});
		ui.Alarms.ClearReceivedCalls();

		await ui.Car.ForgetAsync();

		ui.Toast.Message.Should().BeNullOrEmpty();

		// Once by the change of side itself, and not again by the clearing.
		await ui.Alarms.Received(1).CancelAsync(ReminderGroup.Timer, Arg.Any<CancellationToken>());
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the fixture of a phone that never read its side while sharing is possible.
	/// </summary>
	/// <returns>The fixture.</returns>
	private static UiFixture SideNeverRead()
	{
		var ui = new UiFixture(settings => settings.GetCarAsync().Returns(Car));
		ui.Shares.IsSharingPossible.Returns(true);
		return ui;
	}

	/// <summary>
	/// Builds the fixture of the second person of a shared car.
	/// </summary>
	/// <returns>The fixture.</returns>
	private static UiFixture Member()
	{
		var ui = new UiFixture(settings => settings.GetCarAsync().Returns(Car));
		ui.Shares.IsSharingPossible.Returns(true);
		ui.Shares.IsShared.Returns(true);
		ui.Shares.Current.Returns(new CarShareStatus(CarShareRole.Member, null, null, "key"));
		ui.ShareClient.GetAnswerAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<CarAnswer>(new Error("Test.NoAnswer", "No answer.")));
		return ui;
	}
	#endregion
}
