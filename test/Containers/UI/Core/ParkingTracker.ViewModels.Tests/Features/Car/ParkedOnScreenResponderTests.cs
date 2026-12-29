using NSubstitute;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Shell;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.ViewModels.Tests.Features.Car;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="ParkedOnScreenResponder"/>: a parking found while the app is on screen shows the message with
///              the headline and checks the place, unless the user's position is already followed, and offers the parking space.
/// </summary>
public sealed class ParkedOnScreenResponderTests
{
	#region Respond Tests
	/// <summary>
	/// Verifies that the message is shown and the place is checked with the accuracy of the stop.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Respond_NotFollowing_ShouldShowTheMessageAndCheckThePlace()
	{
		using var ui = new UiFixture();
		using var tabs = new ShellViewModel(ui.BackNavigation);
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		var responder = new ParkedOnScreenResponder(ui.Toast, ui.Car, ui.Spot, ui.SpaceChoice, tabs, ui.Decider);

		await responder.RespondAsync(new ParkedOnScreenEventArgs("Paid parking", UiFixture.Here, 6));

		ui.Toast.Message.Should().Be("🚗 Parked: Paid parking");
		ui.Spot.Status.Title.Should().Be("Pay here");
		await ui.Sender.Received(1).Send(Arg.Is<DecideSpotQuery>(query => query.AccuracyMeters.Equals(6.0)), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the message is still shown but nothing is checked while the user is followed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Respond_Following_ShouldOnlyShowTheMessage()
	{
		using var ui = new UiFixture();
		using var tabs = new ShellViewModel(ui.BackNavigation);
		await ui.Spot.StartTrackingAsync();
		var responder = new ParkedOnScreenResponder(ui.Toast, ui.Car, ui.Spot, ui.SpaceChoice, tabs, ui.Decider);

		await responder.RespondAsync(new ParkedOnScreenEventArgs("Free for you here", UiFixture.Here, null));

		ui.Toast.Message.Should().Be("🚗 Parked: Free for you here");
		await ui.Sender.DidNotReceive().Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the parking space is offered and the Here tab shown only when spaces are near the car.
	/// </summary>
	/// <param name="hasSpaces">Whether spaces are known near the car.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Respond_ShouldShowTheHereTabOnlyWhenTheChoiceOpens(bool hasSpaces)
	{
		using var ui = new UiFixture(settings => settings.GetCarAsync().Returns(new ParkedCar(UiFixture.Here, UiFixture.Start, "Paid parking", string.Empty)));
		using var tabs = new ShellViewModel(ui.BackNavigation);
		if (hasSpaces)
		{
			ui.AnswerSpaces(UiFixture.Here);
		}

		tabs.Select(AppTab.Car);
		var responder = new ParkedOnScreenResponder(ui.Toast, ui.Car, ui.Spot, ui.SpaceChoice, tabs, ui.Decider);

		await responder.RespondAsync(new ParkedOnScreenEventArgs("Paid parking", UiFixture.Here, 6));

		ui.SpaceChoice.IsActive.Should().Be(hasSpaces);
		tabs.Current.Should().Be(hasSpaces ? AppTab.Here : AppTab.Car);
	}

	/// <summary>
	/// Verifies that a missing event is rejected.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Respond_NullEvent_ShouldThrow()
	{
		using var ui = new UiFixture();
		using var tabs = new ShellViewModel(ui.BackNavigation);
		var responder = new ParkedOnScreenResponder(ui.Toast, ui.Car, ui.Spot, ui.SpaceChoice, tabs, ui.Decider);

		var act = () => responder.RespondAsync(null!);

		await act.Should().ThrowAsync<ArgumentNullException>();
	}
	#endregion

	#region Car Park Tests
	/// <summary>
	/// Verifies that a probable car park is said in place of the headline and that no space is offered.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Respond_CarPark_ShouldSaySoAndOfferNoSpace()
	{
		var loss = new GpsFix(UiFixture.Here, 6, 4, UiFixture.Start);
		using var ui = new UiFixture(settings => settings.GetCarAsync().Returns(new ParkedCar(UiFixture.Here, UiFixture.Start, "Paid parking", string.Empty, PlaceKind: ParkingPlaceKind.CarParkGuessed)));
		using var tabs = new ShellViewModel(ui.BackNavigation);
		ui.AnswerSpaces(UiFixture.Here);
		var responder = new ParkedOnScreenResponder(ui.Toast, ui.Car, ui.Spot, ui.SpaceChoice, tabs, ui.Decider);

		await responder.RespondAsync(new ParkedOnScreenEventArgs("Paid parking", UiFixture.Here, 6, new CarParkGuess(loss, null)));

		ui.Toast.Message.Should().Be("Parked, probably in a car park");
		ui.SpaceChoice.IsActive.Should().BeFalse();
	}
	#endregion
}
