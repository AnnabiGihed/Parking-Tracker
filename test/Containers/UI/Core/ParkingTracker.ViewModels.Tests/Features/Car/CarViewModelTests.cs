using NSubstitute;
using ParkingTracker.Application.Features.Availability.Services;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.MapLayers;
using ParkingTracker.ViewModels.Resources;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.ViewModels.Tests.Features.Car;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="CarViewModel"/>: the car is saved where the user or
///              the pin is, with the headline the app showed; without a position nothing is saved; walking directions, "show on
///              map" and "forget" work from the saved car.
/// </summary>
public sealed class CarViewModelTests
{
	#region Save Tests
	/// <summary>
	/// Verifies that without a position nothing is saved and the user is told.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SaveHere_NoPosition_ShouldTellTheUserAndSaveNothing()
	{
		using var ui = new UiFixture();

		var saved = await ui.Car.SaveHereAsync();

		saved.Should().BeFalse();
		ui.Toast.Message.Should().Be("No position yet: turn on my location or tap the map");
		_ = ui.Settings.DidNotReceiveWithAnyArgs().SaveCarAsync(default!);
	}

	/// <summary>
	/// Verifies that the car is saved at the pin with the headline of the last answer and the moment of the clock.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SaveHere_WithPin_ShouldSaveTheCarWithTheHeadline()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		await ui.Spot.HandleMapClickAsync(UiFixture.Here);

		var saved = await ui.Car.SaveHereAsync();

		saved.Should().BeTrue();
		_ = ui.Settings.Received(1).SaveCarAsync(new ParkedCar(UiFixture.Here, UiFixture.Start, "Paid parking", string.Empty));
		ui.Car.Car.Should().NotBeNull();
		ui.Toast.Message.Should().Be("Car position saved");
		ui.Car.ParkedText.Should().Be("Parked 17/11/2026 10:00");
		ui.Car.AddressText.Should().Be(CarViewModel.PositionText);
		ui.Car.AppSaid.Should().Be("Paid parking");
	}
	#endregion

	#region Availability Tests
	/// <summary>
	/// Verifies that a car saved at a fresh fix of the phone is offered to the availability sender with that fix, and one saved at a pin is not.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SaveHere_AtTheFix_ShouldOfferTheFixToTheAvailabilitySender()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		ui.RaiseFix(ui.FixNow(accuracy: 8));

		var saved = await ui.Car.SaveHereAsync();

		saved.Should().BeTrue();
		_ = ui.Availability.Received(1).ReportSavedByHandAsync(UiFixture.Here, 8, UiFixture.Start);
		_ = ui.Settings.Received(1).SaveCarAsync(new ParkedCar(UiFixture.Here, UiFixture.Start, string.Empty, string.Empty, 8));
	}

	/// <summary>
	/// Verifies that a car saved at a pin is not offered, because the phone is not known to stand there.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SaveHere_AtAPin_ShouldOfferNothing()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		await ui.Spot.HandleMapClickAsync(UiFixture.Here);

		await ui.Car.SaveHereAsync();

		_ = ui.Availability.DidNotReceiveWithAnyArgs().ReportSavedByHandAsync(default, default, default);
		_ = ui.Settings.Received(1).SaveCarAsync(Arg.Is<ParkedCar>(car => car.AccuracyMetres == null));
	}

	/// <summary>
	/// Verifies that a car saved at a fix that is too old keeps no accuracy, so that its departure is never shared.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SaveHere_AtAnOldFix_ShouldSaveNoAccuracy()
	{
		using var ui = new UiFixture();
		ui.AnswerChecks(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable)));
		ui.RaiseFix(ui.FixNow(accuracy: 8));
		ui.Clock.Advance(AvailabilityRules.FreshFixLimit);

		await ui.Car.SaveHereAsync();

		_ = ui.Settings.Received(1).SaveCarAsync(Arg.Is<ParkedCar>(car => car.Point == UiFixture.Here && car.AccuracyMetres == null));
	}
	#endregion

	#region Saved Car Tests
	/// <summary>
	/// Verifies that the saved car is read when loaded and walking directions to it are opened in Google Maps.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task WalkToCar_SavedCar_ShouldOpenWalkingDirections()
	{
		using var ui = SavedCarFixture();
		var car = await BuildCarViewModelAsync(ui);

		await car.WalkToCarAsync();

		await ui.Launcher.Received(1).OpenAsync(new Uri("https://www.google.com/maps/dir/?api=1&destination=50.825000,4.360600&travelmode=walking"), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that "show on map" asks the map to centre on the car at zoom level 18.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ShowOnMap_SavedCar_ShouldAskTheMapToCentreOnTheCar()
	{
		using var ui = SavedCarFixture();
		var car = await BuildCarViewModelAsync(ui);
		MapViewRequest? shown = null;
		car.ShowRequested += (_, e) => shown = e.Value;

		car.ShowOnMap();

		shown.Should().Be(new MapViewRequest(UiFixture.Here, 18));
	}

	/// <summary>
	/// Verifies that forgetting the car clears the setting, the car and its popup.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Forget_SavedCar_ShouldClearTheSettingAndTheCar()
	{
		using var ui = SavedCarFixture();
		var car = await BuildCarViewModelAsync(ui);

		await car.ForgetAsync();

		_ = ui.Settings.Received(1).LeaveCarAsync(Arg.Any<ParkedCar>());
		car.Car.Should().BeNull();
		car.PopupHtml.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a car read back from the store in UTC shows its parked time in the phone's time zone; the emulator run
	/// of 2026-12-10 showed it one hour behind the phone's clock in Brussels.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ParkedText_CarStoredInUtc_ShouldShowThePhonesLocalTime()
	{
		using var ui = SavedCarFixture();
		ui.Clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("UTC+1", TimeSpan.FromHours(1), "UTC+1", "UTC+1"));
		var car = await BuildCarViewModelAsync(ui);

		car.ParkedText.Should().Be("Parked 17/11/2026 11:00");
	}
	#endregion

	#region Other Phone Tests
	/// <summary>
	/// Verifies that "I left" with a car parked later from another phone shows that car, says so and offers no "Undo".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Forget_NewerCarSaved_ShouldShowItAndClearNothing()
	{
		using var ui = SavedCarFixture();
		var car = await BuildCarViewModelAsync(ui);
		var newer = car.Car! with { Time = UiFixture.Start.AddMinutes(5) };
		ui.Settings.LeaveCarAsync(Arg.Any<ParkedCar>()).Returns(CarLeaveOutcome.NewerCar);
		ui.Settings.GetCarAsync().Returns(newer);

		await car.ForgetAsync();

		car.Car.Should().Be(newer);
		ui.Toast.Message.Should().Be("A newer parking place is saved for the car. It was not cleared.");
		ui.Toast.PendingAction.Should().BeNull();
		await ui.Planner.DidNotReceiveWithAnyArgs().CancelAsync(default);
	}

	/// <summary>
	/// Verifies that the timer of the newer car is planned again after "I left" found it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Forget_NewerCarWithATimer_ShouldPlanItsTimer()
	{
		using var ui = SavedCarFixture();
		var car = await BuildCarViewModelAsync(ui);
		var newer = car.Car! with { Time = UiFixture.Start.AddMinutes(5) };
		ui.Settings.LeaveCarAsync(Arg.Any<ParkedCar>()).Returns(CarLeaveOutcome.NewerCar);
		ui.Settings.GetCarAsync().Returns(newer);
		ui.Settings.GetTimerAsync().Returns(new ParkingTimer(UiFixture.Start.AddHours(2), 120));
		ui.Alarms.ClearReceivedCalls();

		await car.ForgetAsync();

		await ui.Alarms.Received(1).ScheduleAsync(Arg.Is<IReadOnlyList<ReminderAlarm>>(plan => plan.Count == 2), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a car that somebody else already removed is not offered back with "Undo".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Forget_AlreadyGone_ShouldOfferNoUndo()
	{
		using var ui = SavedCarFixture();
		var car = await BuildCarViewModelAsync(ui);
		ui.Settings.LeaveCarAsync(Arg.Any<ParkedCar>()).Returns(CarLeaveOutcome.AlreadyGone);

		await car.ForgetAsync();

		car.Car.Should().BeNull();
		ui.Toast.PendingAction.Should().BeNull();
	}
	#endregion

	#region Widget Tests
	/// <summary>
	/// Verifies that opening the app, saving, moving, changing the kind of place, undoing, the timer, the network and clearing the car each ask
	/// for a new drawing of the home screen widget.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CarAndTimerChanges_ShouldDrawTheWidgetAgain()
	{
		using var ui = new UiFixture();
		ParkedCar? stored = null;
		ui.Settings.GetCarAsync().Returns(_ => stored);
		ui.Settings.When(settings => settings.SaveCarAsync(Arg.Any<ParkedCar>())).Do(call => stored = call.Arg<ParkedCar>());
		ui.Settings.When(settings => settings.LeaveCarAsync(Arg.Any<ParkedCar>())).Do(_ => stored = null);
		await ui.Spot.HandleMapClickAsync(UiFixture.Here);

		await ui.Car.SaveHereAsync();
		await ShouldHaveAskedAsync(ui);

		await ui.Car.LoadAsync();
		await ShouldHaveAskedAsync(ui);

		await ui.Car.MoveToSpaceAsync(ui.Car.Car!, new GeoPoint(50.8251, 4.3607));
		await ShouldHaveAskedAsync(ui);

		await ui.Car.SayInCarParkAsync();
		await ShouldHaveAskedAsync(ui);

		await ui.Car.SayOnStreetAsync();
		await ShouldHaveAskedAsync(ui);

		await ui.Car.StartTimerAsync();
		await ShouldHaveAskedAsync(ui);

		await ui.Car.StopTimerAsync();
		await ShouldHaveAskedAsync(ui);

		await ui.Car.HandleNetworkReturnedAsync();
		await ShouldHaveAskedAsync(ui);

		await ui.Car.ForgetAsync();
		await ShouldHaveAskedAsync(ui);

		await ui.Toast.RunActionAsync();
		await ShouldHaveAskedAsync(ui);
	}
	#endregion

	#region Shared Car Tests
	/// <summary>
	/// Verifies that a shared car read without a timer cancels no alarm: the read can be old or have failed.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Load_SharedCarWithoutATimer_ShouldCancelNoAlarm()
	{
		using var ui = new UiFixture();
		ui.Settings.GetParkingAsync().Returns(new SavedParking(new ParkedCar(UiFixture.Here, UiFixture.Start, string.Empty, string.Empty), null));
		ui.Sharing.Store.IsShared.Returns(true);

		await ui.Car.LoadAsync();

		await ui.Alarms.DidNotReceiveWithAnyArgs().CancelAsync(default);
	}

	/// <summary>
	/// Verifies that a car the driver saves and that is lost to a change of sharing is not reported as saved.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task SaveHere_DroppedBySharing_ShouldSayNothingWasSaved()
	{
		using var ui = new UiFixture();
		ui.Settings.SaveCarAsync(Arg.Any<ParkedCar>()).Returns(CarSaveOutcome.DroppedBySharing);
		ui.RaiseFix(ui.FixNow());

		var saved = await ui.Car.SaveHereAsync();

		saved.Should().BeFalse();
		ui.Car.Car.Should().BeNull();
		ui.Toast.Message.Should().NotBe(CarTabTexts.ToastCarSaved);
	}

	/// <summary>
	/// Verifies that the driver is told when a waiting change was lost.
	/// </summary>
	[Fact]
	public void ChangeDropped_WhenRaised_ShouldShowTheMessage()
	{
		using var ui = new UiFixture();

		ui.Sharing.Store.ChangeDropped += Raise.Event();

		ui.Toast.Message.Should().Be(CarShareTexts.ChangeDropped);
	}

	/// <summary>
	/// Verifies that "Undo" no longer saves the car once the side of the shared car changed, so that it never reaches another car.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task Undo_AfterTheSideChanged_ShouldSaveNothing()
	{
		var parked = new ParkedCar(UiFixture.Here, UiFixture.Start, "Free for you here", string.Empty);
		using var ui = new UiFixture(settings => settings.GetCarAsync().Returns(parked));
		ui.Settings.LeaveCarAsync(Arg.Any<ParkedCar>()).Returns(CarLeaveOutcome.Removed);
		await ui.Car.LoadAsync();
		await ui.Car.ForgetAsync();
		ui.Settings.GetCarAsync().Returns((ParkedCar?)null);

		ui.Sharing.Store.RoleChanged += Raise.Event();
		ui.Settings.ClearReceivedCalls();
		await ui.Toast.RunActionAsync();

		await ui.Settings.DidNotReceiveWithAnyArgs().SaveCarAsync(null!);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Verifies that the widget was asked for and forgets the calls.
	/// </summary>
	/// <param name="ui">The fixture.</param>
	/// <returns>A task that completes when the assertion has run.</returns>
	private static async Task ShouldHaveAskedAsync(UiFixture ui)
	{
		await ui.Widget.ReceivedWithAnyArgs(1).RefreshAsync(default).ConfigureAwait(false);
		ui.Widget.ClearReceivedCalls();
	}

	/// <summary>
	/// Builds the fixture whose settings already hold a parked car, before any view model reads them.
	/// </summary>
	/// <returns>The fixture.</returns>
	private static UiFixture SavedCarFixture()
	{
		return new UiFixture(settings => settings.GetCarAsync().Returns(new ParkedCar(UiFixture.Here, UiFixture.Start, "Free for you here", string.Empty)));
	}

	/// <summary>
	/// Builds a car view model over the fixture and lets it read the saved car.
	/// </summary>
	/// <param name="ui">The fixture.</param>
	/// <returns>A task with the car view model, after it read the saved car.</returns>
	private static async Task<CarViewModel> BuildCarViewModelAsync(UiFixture ui)
	{
		var car = new CarViewModel(ui.Settings, ui.Launcher, ui.Spot, ui.Toast, ui.Clock, ui.Alarms, ui.Notifier, ui.AlertCoordinator, ui.ActivityPermissions, ui.Flusher, ui.Availability, ui.OccupiedSpaceConsent, ui.Planner, ui.CardReminders, ui.Widget, new TimerRestorer(ui.Settings, ui.Alarms, ui.Clock), ui.Sharing, ui.Decider);
		await car.LoadAsync().ConfigureAwait(false);
		return car;
	}
	#endregion
}
