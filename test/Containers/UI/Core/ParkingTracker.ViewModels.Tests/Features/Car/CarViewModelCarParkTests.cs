using NSubstitute;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Resources;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.ViewModels.Tests.Features.Car;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for the car park part of <see cref="CarViewModel"/> (ADR-0055): a guess is worded as a guess and keeps the rules of
///              the street, the word of the driver hides or restores them, and a car that changed meanwhile is left alone.
/// </summary>
public sealed class CarViewModelCarParkTests
{
	#region Static Instances
	/// <summary>
	/// A car on the street with a confirmed space.
	/// </summary>
	private static readonly ParkedCar OnStreet = new(UiFixture.Here, UiFixture.Start, "Paid parking", string.Empty, 9, SpaceConfirmed: true);

	/// <summary>
	/// A car that the app thinks is in a car park.
	/// </summary>
	private static readonly ParkedCar Guessed = new(UiFixture.Here, UiFixture.Start, "Paid parking", "Centre", 9, PlaceKind: ParkingPlaceKind.CarParkGuessed);
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Builds the view models with a saved car that is on screen.
	/// </summary>
	/// <param name="car">The car.</param>
	/// <returns>A task with the fixture.</returns>
	private static async Task<UiFixture> ShowAsync(ParkedCar car)
	{
		var ui = new UiFixture(settings => settings.GetCarAsync().Returns(car));
		await ui.Car.LoadAsync().ConfigureAwait(false);
		return ui;
	}
	#endregion

	#region Text Tests
	/// <summary>
	/// Verifies that a guess names the car park as probable and keeps the rules of the street in view.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Texts_Guessed_ShouldSoundLikeAGuessAndKeepTheRules()
	{
		using var ui = await ShowAsync(Guessed);

		ui.Car.AddressText.Should().Be("Probably in car park Centre");
		ui.Car.AppSaid.Should().Be("If you are on the street: Paid parking");
		(ui.Car.CanSayCarPark, ui.Car.IsInCarPark).Should().Be((true, true));
	}

	/// <summary>
	/// Verifies that a confirmed car park hides the rules of the street.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Texts_Confirmed_ShouldHideTheRules()
	{
		using var ui = await ShowAsync(Guessed with { PlaceKind = ParkingPlaceKind.CarParkConfirmed, Where = string.Empty });

		ui.Car.AddressText.Should().Be("In a car park");
		ui.Car.AppSaid.Should().BeEmpty();
		(ui.Car.CanSayCarPark, ui.Car.IsInCarPark).Should().Be((false, true));
	}
	#endregion

	#region Say Tests
	/// <summary>
	/// Verifies that a car on the street gives up its confirmed space when the driver says it is in a car park.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SayInCarPark_ConfirmedSpace_ShouldGiveUpTheSpace()
	{
		using var ui = await ShowAsync(OnStreet);

		await ui.Car.SayInCarParkAsync();

		_ = ui.Settings.Received(1).SaveCarAsync(OnStreet with { SpaceConfirmed = false, PlaceKind = ParkingPlaceKind.CarParkConfirmed });
		ui.Car.AddressText.Should().Be("In a car park");
	}

	/// <summary>
	/// Verifies that confirming a guess keeps the name of the car park.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SayInCarPark_Guess_ShouldKeepTheName()
	{
		using var ui = await ShowAsync(Guessed);

		await ui.Car.SayInCarParkAsync();

		ui.Car.AddressText.Should().Be("In car park Centre");
	}

	/// <summary>
	/// Verifies that a car on the street after all is checked at once, and that no late stop is shared.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SayOnStreet_Guess_ShouldCheckTheRulesAndShareNothing()
	{
		using var ui = await ShowAsync(Guessed);
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));

		await ui.Car.SayOnStreetAsync();

		_ = ui.Settings.Received(1).SaveCarAsync(Guessed with { PlaceKind = ParkingPlaceKind.Street, Where = string.Empty });
		_ = ui.Sender.Received(1).Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
		ui.Car.AppSaid.Should().Be(ui.Spot.LastHeadline).And.NotBeEmpty();
		ui.Car.IsInCarPark.Should().BeFalse();
		_ = ui.Availability.DidNotReceiveWithAnyArgs().ReportStopConfirmedAsync(default, default);
	}

	/// <summary>
	/// Verifies that a car that was replaced meanwhile is shown and not changed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SayInCarPark_CarReplaced_ShouldLeaveTheNewCarAlone()
	{
		using var ui = await ShowAsync(OnStreet);
		var renewed = OnStreet with { Time = OnStreet.Time.AddHours(1) };
		ui.Settings.GetCarAsync().Returns(renewed);

		await ui.Car.SayInCarParkAsync();

		_ = ui.Settings.DidNotReceiveWithAnyArgs().SaveCarAsync(default!);
		ui.Car.Car.Should().Be(renewed);
		ui.Toast.Message.Should().Be(CarTabTexts.SpaceChoiceCarGone);
	}

	/// <summary>
	/// Verifies that a refused write is said and changes nothing on screen.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SayInCarPark_WriteRefused_ShouldSaySo()
	{
		using var ui = await ShowAsync(OnStreet);
		ui.Settings.SaveCarAsync(Arg.Any<ParkedCar>()).Returns(Task.FromException<CarSaveOutcome>(new InvalidOperationException("Refused")));

		await ui.Car.SayInCarParkAsync();

		ui.Car.Car.Should().Be(OnStreet);
		ui.Toast.Message.Should().Be(CarTabTexts.PlaceKindSaveFailed);
	}

	/// <summary>
	/// Verifies that the rules of the street are not checked again for a confirmed car park when the network returns.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task NetworkReturned_Confirmed_ShouldNotCheckTheStreet()
	{
		using var ui = await ShowAsync(Guessed with { PlaceKind = ParkingPlaceKind.CarParkConfirmed });

		await ui.Car.HandleNetworkReturnedAsync();

		_ = ui.Sender.DidNotReceive().Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an exact space on the street ends the guess of a car park.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task MoveToSpace_Guess_ShouldPutTheCarOnTheStreet()
	{
		using var ui = await ShowAsync(Guessed);

		await ui.Car.MoveToSpaceAsync(Guessed, UiFixture.Here);

		ui.Car.Car!.PlaceKind.Should().Be(ParkingPlaceKind.Street);
		ui.Car.Car.SpaceConfirmed.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a changed answer for a guess is announced as one that holds only on the street.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task NetworkReturned_Guess_ShouldAnnounceTheRulesAsOnlyOnTheStreet()
	{
		using var ui = await ShowAsync(Guessed);
		ui.AnswerChecks(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.Offline)));

		await ui.Car.HandleNetworkReturnedAsync();

		await ui.Notifier.Received(1).NotifyAsync(CarTabTexts.StatusUpdatedTitle, $"If you are on the street: {ui.Spot.LastHeadline}", Arg.Any<CancellationToken>());
	}
	#endregion
}
