using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Application.Features.SpotDecisions.Queries.FindNearbySpaces;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.SavedPlaces.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Resources;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.Car;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="SpaceChoiceViewModel"/> and <see cref="CarViewModel.MoveToSpaceAsync"/>: the choice opens on the
///              nearest space, a tap picks a space within reach, "Confirm" moves only the point of the saved car and shares nothing,
///              and a cleared, replaced or unwritable car, a late answer and "Close" leave the car as it was.
/// </summary>
public sealed class SpaceChoiceViewModelTests
{
	#region Static Instances
	/// <summary>
	/// The space nearest to the car, about 3 metres north of it.
	/// </summary>
	private static readonly GeoPoint Near = new(UiFixture.Here.Latitude + 0.00003, UiFixture.Here.Longitude);

	/// <summary>
	/// A second space, about 30 metres north of the car.
	/// </summary>
	private static readonly GeoPoint Far = new(UiFixture.Here.Latitude + 0.0003, UiFixture.Here.Longitude);

	/// <summary>
	/// The saved car the tests start from.
	/// </summary>
	private static readonly ParkedCar Saved = new(UiFixture.Here, UiFixture.Start, "Paid parking", "Rue de la Loi 1", 9);
	#endregion

	#region Open Tests
	/// <summary>
	/// Verifies that an offer opens the choice with the nearest space selected.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Offer_SpacesNear_ShouldOpenOnTheNearest()
	{
		using var ui = Parked();

		var opened = await ui.SpaceChoice.OfferAsync();

		opened.Should().BeTrue();
		ui.SpaceChoice.IsActive.Should().BeTrue();
		ui.SpaceChoice.Selected.Should().Be(Near);
		ui.SpaceChoice.Spaces.Should().Equal(Near, Far);
	}

	/// <summary>
	/// Verifies that an offer says nothing when there is no car, no space or the read failed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Offer_NothingToChoose_ShouldDoAndSayNothing()
	{
		using var noCar = new UiFixture();
		using var noSpaces = Parked();
		noSpaces.AnswerSpaces();
		using var failed = Parked();
		Fail(failed);

		foreach (var ui in new[] { noCar, noSpaces, failed })
		{
			(await ui.SpaceChoice.OfferAsync()).Should().BeFalse();
			ui.SpaceChoice.IsActive.Should().BeFalse();
			ui.Toast.IsVisible.Should().BeFalse();
		}
	}

	/// <summary>
	/// Verifies that a request of the driver says why the choice cannot open.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_NothingToChoose_ShouldSayWhy()
	{
		using var noCar = new UiFixture();
		using var noSpaces = Parked();
		noSpaces.AnswerSpaces();
		using var failed = Parked();
		Fail(failed);

		(await noCar.SpaceChoice.StartAsync()).Should().BeFalse();
		(await noSpaces.SpaceChoice.StartAsync()).Should().BeFalse();
		(await failed.SpaceChoice.StartAsync()).Should().BeFalse();

		noCar.Toast.Message.Should().Be(CarTabTexts.SpaceChoiceCarGone);
		noSpaces.Toast.Message.Should().Be(CarTabTexts.SpaceChoiceNoSpaces);
		failed.Toast.Message.Should().Be(CarTabTexts.SpaceChoiceLoadFailed);
	}

	/// <summary>
	/// Verifies that nothing opens while the place picker owns the map, and that a choice open for the same car stays as it is.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Offer_PickerOpenOrAlreadyOpen_ShouldChangeNothing()
	{
		using var picking = Parked();
		picking.Picker.Start(PlaceKind.Home);
		using var open = Parked();
		await open.SpaceChoice.OfferAsync();

		(await picking.SpaceChoice.OfferAsync()).Should().BeFalse();
		(await open.SpaceChoice.StartAsync()).Should().BeTrue();

		_ = picking.Sender.DidNotReceive().Send(Arg.Any<FindNearbySpacesQuery>(), Arg.Any<CancellationToken>());
		_ = open.Sender.Received(1).Send(Arg.Any<FindNearbySpacesQuery>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the answer of a load that was closed meanwhile is dropped.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Offer_ClosedBeforeTheAnswer_ShouldStayClosed()
	{
		using var ui = Parked();
		var answer = new TaskCompletionSource<Result<IReadOnlyList<ReservedSpace>>>();
		ui.Sender.Send(Arg.Any<FindNearbySpacesQuery>(), Arg.Any<CancellationToken>()).Returns(answer.Task);
		var offer = ui.SpaceChoice.StartAsync();

		ui.SpaceChoice.Close();
		answer.SetResult(Result.Success<IReadOnlyList<ReservedSpace>>([new ReservedSpace(Near, 0)]));

		(await offer).Should().BeFalse();
		ui.SpaceChoice.IsActive.Should().BeFalse();
		ui.Toast.IsVisible.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a choice left open for an earlier parking is replaced when the driver asks again after a new one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_OpenForAnEarlierParking_ShouldOfferTheSpacesOfTheNewOne()
	{
		using var ui = Parked();
		await ui.SpaceChoice.OfferAsync();
		var renewed = Saved with { Point = Far, Time = Saved.Time.AddHours(1) };
		ui.Settings.GetCarAsync().Returns(renewed);
		ui.AnswerSpaces(Far);

		(await ui.SpaceChoice.StartAsync()).Should().BeTrue();
		ui.SpaceChoice.Spaces.Should().Equal(Far);
		await ui.SpaceChoice.ConfirmAsync();

		_ = ui.Settings.Received(1).SaveCarAsync(renewed with { SpaceConfirmed = true });
	}

	/// <summary>
	/// Verifies that the spaces of a car that was cleared while they were loading are dropped.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Offer_CarClearedWhileLoading_ShouldStayClosed()
	{
		using var ui = Parked();
		await ui.Car.LoadAsync();
		var answer = new TaskCompletionSource<Result<IReadOnlyList<ReservedSpace>>>();
		ui.Sender.Send(Arg.Any<FindNearbySpacesQuery>(), Arg.Any<CancellationToken>()).Returns(answer.Task);
		var offer = ui.SpaceChoice.OfferAsync();

		await ui.Car.ForgetAsync();
		answer.SetResult(Result.Success<IReadOnlyList<ReservedSpace>>([new ReservedSpace(Near, 0)]));

		(await offer).Should().BeFalse();
		ui.SpaceChoice.IsActive.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that after an offer without spaces, a new parking that reaches the Car tab during the next offer does not cancel it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Offer_NewParkingAfterAnOfferWithoutSpaces_ShouldOpen()
	{
		using var ui = Parked();
		await ui.Car.LoadAsync();
		ui.AnswerSpaces();
		await ui.SpaceChoice.OfferAsync();
		ui.AnswerSpaces(Far);
		var renewed = Saved with { Point = Far, Time = Saved.Time.AddHours(1) };
		var read = new TaskCompletionSource<ParkedCar?>();
		ui.Settings.GetCarAsync().Returns(read.Task, Task.FromResult<ParkedCar?>(renewed));
		var offer = ui.SpaceChoice.OfferAsync();

		await ui.Car.LoadAsync();
		read.SetResult(renewed);

		(await offer).Should().BeTrue();
		ui.SpaceChoice.Spaces.Should().Equal(Far);
	}

	/// <summary>
	/// Verifies that a car that cannot be read is told as a failed load, not as a car that is gone.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_CarUnreadable_ShouldSayThatLoadingFailed()
	{
		using var ui = Parked();
		ui.Settings.GetCarAsync().ThrowsAsync(new SavedDataUnreadableException("unreadable", "code", isTemporary: true));

		(await ui.SpaceChoice.StartAsync()).Should().BeFalse();

		ui.Toast.Message.Should().Be(CarTabTexts.SpaceChoiceLoadFailed);
	}
	#endregion

	#region Pick Tests
	/// <summary>
	/// Verifies that a tap selects the nearest space and a tap more than 15 metres from every space is ignored.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Pick_Tap_ShouldSelectTheNearestSpaceWithinReach()
	{
		using var ui = Parked();
		await ui.SpaceChoice.OfferAsync();

		ui.SpaceChoice.Pick(new GeoPoint(Far.Latitude + 0.00005, Far.Longitude));
		ui.SpaceChoice.Selected.Should().Be(Far);

		ui.SpaceChoice.Pick(new GeoPoint(Far.Latitude + 0.0002, Far.Longitude));
		ui.SpaceChoice.Selected.Should().Be(Far);
	}
	#endregion

	#region Confirm Tests
	/// <summary>
	/// Verifies that "Confirm" saves the car at the space as a confirmed space (ADR-0054) with everything else unchanged, closes, and sends no spot availability.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Confirm_ShouldMoveOnlyThePointAndClose()
	{
		using var ui = Parked();
		await ui.Car.LoadAsync();
		await ui.SpaceChoice.OfferAsync();
		ui.SpaceChoice.Pick(Far);

		await ui.SpaceChoice.ConfirmAsync();

		_ = ui.Settings.Received(1).SaveCarAsync(Saved with { Point = Far, SpaceConfirmed = true });
		ui.Car.Car!.Point.Should().Be(Far);
		ui.Car.Car.SpaceConfirmed.Should().BeTrue();
		ui.Car.Car.Time.Should().Be(Saved.Time);
		ui.SpaceChoice.IsActive.Should().BeFalse();
		ui.SpaceChoice.Spaces.Should().BeEmpty();
		ui.Availability.ReceivedCalls().Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a car replaced by a new parking saves nothing, is told and closes the choice.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Confirm_CarReplaced_ShouldSaveNothingAndTell()
	{
		using var ui = Parked();
		await ui.SpaceChoice.OfferAsync();
		ui.Settings.GetCarAsync().Returns(Saved with { Time = Saved.Time.AddHours(1) });

		await ui.SpaceChoice.ConfirmAsync();

		_ = ui.Settings.DidNotReceiveWithAnyArgs().SaveCarAsync(default!);
		ui.Toast.Message.Should().Be(CarTabTexts.SpaceChoiceCarGone);
		ui.SpaceChoice.IsActive.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a refused write is told and leaves the choice open to try again, whether or not the Car tab has read the car.
	/// </summary>
	/// <param name="isCarLoaded">Whether the Car tab has read the car.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Confirm_WriteRefused_ShouldTellAndStayOpen(bool isCarLoaded)
	{
		using var ui = Parked();
		if (isCarLoaded)
		{
			await ui.Car.LoadAsync();
		}

		await ui.SpaceChoice.OfferAsync();
		ui.Settings.SaveCarAsync(Arg.Any<ParkedCar>()).ThrowsAsync(new InvalidOperationException("refused"));

		await ui.SpaceChoice.ConfirmAsync();

		ui.Toast.Message.Should().Be(CarTabTexts.SpaceChoiceSaveFailed);
		ui.SpaceChoice.IsActive.Should().BeTrue();
		ui.SpaceChoice.IsSaving.Should().BeFalse();
		ui.Car.Car?.Point.Should().Be(UiFixture.Here);
	}

	/// <summary>
	/// Verifies that "Confirm" is not entered twice and "Close" is ignored while saving.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Confirm_WhileSaving_ShouldIgnoreASecondConfirmAndClose()
	{
		using var ui = Parked();
		await ui.SpaceChoice.OfferAsync();
		var write = new TaskCompletionSource<CarSaveOutcome>();
		ui.Settings.SaveCarAsync(Arg.Any<ParkedCar>()).Returns(write.Task);
		var first = ui.SpaceChoice.ConfirmAsync();

		await ui.SpaceChoice.ConfirmAsync();
		ui.SpaceChoice.Close();

		ui.SpaceChoice.IsActive.Should().BeTrue();
		write.SetResult(CarSaveOutcome.Saved);
		await first;
		_ = ui.Settings.Received(1).SaveCarAsync(Arg.Any<ParkedCar>());
		ui.SpaceChoice.IsActive.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the bar closes before the new place is checked, and that a car cleared during that check does not come back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Confirm_CarClearedDuringTheCheck_ShouldCloseAtOnceAndNotBringTheCarBack()
	{
		using var ui = Parked();
		await ui.Car.LoadAsync();
		await ui.SpaceChoice.OfferAsync();
		var check = new TaskCompletionSource<Result<SpotDecision>>();
		ui.Sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(check.Task);

		var confirm = ui.SpaceChoice.ConfirmAsync();

		ui.SpaceChoice.IsActive.Should().BeFalse();
		confirm.IsCompleted.Should().BeFalse();
		await ui.Car.ForgetAsync();
		check.SetResult(Result.Success(SpotDecision.Create(Verdict.Reserved, DecisionReason.Of(ReasonCode.SectorListUnavailable))));
		await confirm;
		ui.Car.Car.Should().BeNull();
	}
	#endregion

	#region Close Tests
	/// <summary>
	/// Verifies that "Close" leaves the car where it was.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Close_ShouldLeaveTheCarWhereItWas()
	{
		using var ui = Parked();
		await ui.SpaceChoice.OfferAsync();

		ui.SpaceChoice.Close();

		ui.SpaceChoice.IsActive.Should().BeFalse();
		ui.SpaceChoice.Selected.Should().BeNull();
		_ = ui.Settings.DidNotReceiveWithAnyArgs().SaveCarAsync(default!);
	}

	/// <summary>
	/// Verifies that clearing the car closes the choice.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CarCleared_ShouldCloseTheChoice()
	{
		using var ui = Parked();
		await ui.Car.LoadAsync();
		await ui.SpaceChoice.OfferAsync();

		await ui.Car.ForgetAsync();

		ui.SpaceChoice.IsActive.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a new parking shown on the Car tab closes the choice of the earlier one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CarReplaced_ShouldCloseTheChoice()
	{
		using var ui = Parked();
		await ui.Car.LoadAsync();
		await ui.SpaceChoice.OfferAsync();
		ui.Settings.GetCarAsync().Returns(Saved with { Time = Saved.Time.AddHours(1) });

		await ui.Car.LoadAsync();

		ui.SpaceChoice.IsActive.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that forgetting the account data closes the choice.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task DataReset_ShouldCloseTheChoice()
	{
		using var ui = Parked();
		await ui.SpaceChoice.OfferAsync();

		ui.ResetNotice.Raise();

		ui.SpaceChoice.IsActive.Should().BeFalse();
	}
	#endregion

	#region Car Park Tests
	/// <summary>
	/// Verifies that no space on the street is offered for a car in a car park, and that the driver who asks hears why.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Open_CarInACarPark_ShouldNotOpenAndSayWhyWhenAsked()
	{
		using var ui = new UiFixture(settings => settings.GetCarAsync().Returns(Saved with { PlaceKind = ParkingPlaceKind.CarParkGuessed }));
		ui.AnswerSpaces(Near);

		(await ui.SpaceChoice.OfferAsync()).Should().BeFalse();
		ui.Toast.IsVisible.Should().BeFalse();
		(await ui.SpaceChoice.StartAsync()).Should().BeFalse();
		ui.Toast.Message.Should().Be(CarTabTexts.SpaceChoiceInCarPark);
	}

	/// <summary>
	/// Verifies that an open choice closes when the driver says that the car is in a car park.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SayInCarPark_ChoiceOpen_ShouldCloseIt()
	{
		using var ui = Parked();
		await ui.Car.LoadAsync();
		await ui.SpaceChoice.OfferAsync();

		await ui.Car.SayInCarParkAsync();

		ui.SpaceChoice.IsActive.Should().BeFalse();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the fixture with the saved car and two spaces near it.
	/// </summary>
	/// <returns>The fixture.</returns>
	private static UiFixture Parked()
	{
		var ui = new UiFixture(settings => settings.GetCarAsync().Returns(Saved));
		ui.AnswerSpaces(Near, Far);
		return ui;
	}

	/// <summary>
	/// Makes the read of the spaces fail.
	/// </summary>
	/// <param name="ui">The fixture.</param>
	private static void Fail(UiFixture ui)
	{
		ui.Sender.Send(Arg.Any<FindNearbySpacesQuery>(), Arg.Any<CancellationToken>())
			.Returns(Result.Failure<IReadOnlyList<ReservedSpace>>(new Error("ParkingBrussels.Offline", "offline")));
	}
	#endregion
}
