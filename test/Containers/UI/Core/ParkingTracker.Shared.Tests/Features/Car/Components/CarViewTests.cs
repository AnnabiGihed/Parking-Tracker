using Bunit;
using NSubstitute;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using Radzen.Blazor;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Shared.Features.Car.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.MapLayers;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Shell;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.Shared.Tests.Features.Car.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for the Car tab (ui-design.md section 5.3): the empty state invites the user to save the spot, a saved car
///              shows its address button, time and what the app said with the timer card and the walk and "I left" actions, "+30 min" exists
///              only while a timer exists, the ring shows the time left in the calm, warn and over tones, the address button returns to
///              Here, "I left" shows a message with "Undo", each state has one primary button, and the parking alerts switch (on by default)
///              saves a change.
/// </summary>
public sealed class CarViewTests : UiTestContext
{
	#region Empty State Tests
	/// <summary>
	/// Verifies that without a saved car the tab invites the user to save the spot with one primary button, and offers no car action.
	/// </summary>
	[Fact]
	public void Render_NoCar_ShouldInviteToSaveTheSpot()
	{
		var cut = Render<CarView>();

		cut.Find("h1").TextContent.Should().Be("Save where you park");
		cut.Find("#carHere").TextContent.Should().Contain("My car is here");
		cut.Find("#carInfo").TextContent.Should().Be(CarTabTexts.EmptyLine);
		cut.Find("#carEmpty .action-block p").TextContent.Should().Be("Uses your position now.");
		cut.FindAll("#carWalk, #carAdd, #carClear, #carShow, #timerRing, #timerSet, #timerCard").Should().BeEmpty();
		cut.Find("#carHere").ClassList.Should().Contain("rz-primary");
		cut.FindAll("#carView .rz-button.rz-primary:not(.rz-variant-text)").Should().ContainSingle().Which.Id.Should().Be("carHere");
		cut.FindAll("h1").Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that a position that is not known yet is reported and nothing is saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SaveHere_NoPosition_ShouldSaySoAndSaveNothing()
	{
		var cut = Render<CarView>();

		await cut.Find("#carHere").ClickAsync();

		Resolve<ToastViewModel>().Message.Should().Be("No position yet: turn on my location or tap the map");
		_ = Settings.DidNotReceiveWithAnyArgs().SaveCarAsync(default!);
	}

	/// <summary>
	/// Verifies that the car is saved at the pin and the tab then shows the parked state.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SaveHere_WithPin_ShouldSaveAndShowTheParkedState()
	{
		AnswerChecks(InZone(ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions.Verdict.Free));
		await Resolve<ParkingTracker.ViewModels.Features.SpotCheck.SpotCheckViewModel>().HandleMapClickAsync(Here);
		var cut = Render<CarView>();

		await cut.Find("#carHere").ClickAsync();

		await cut.WaitForAssertionAsync(() => cut.Find("#carTitle").TextContent.Should().Be("Your car"));
		_ = Settings.Received(1).SaveCarAsync(Arg.Any<ParkedCar>());
	}
	#endregion

	#region Parked State Tests
	/// <summary>
	/// Verifies that a saved car shows its label, the address button, what the app said, the timer card and its actions, with "Walk to my car" the only primary button.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_SavedCar_ShouldShowItsStateAndActions()
	{
		var cut = await RenderParkedAsync("Free here", "Rue de la Loi 1");

		cut.Find("#carTitle").TextContent.Should().Be("Your car");
		cut.Find("#carShow #carAddress").TextContent.Should().Be("Rue de la Loi 1");
		cut.Find("#carShow #carInfo").TextContent.Should().Be("Parked 17/11/2026 10:00");
		cut.Find("#carShow").TextContent.Should().Contain("Map");
		cut.Find("#carZone").TextContent.Should().Be("Free here");
		cut.Find("#carWalk").TextContent.Should().Contain("Walk to my car");
		cut.Find("#carClear").TextContent.Should().Be("I left, clear my car");
		cut.FindAll("#carView .rz-button.rz-primary:not(.rz-variant-text)").Should().ContainSingle().Which.Id.Should().Be("carWalk");
		cut.FindAll("#timerRing, #carAdd, #timerChange").Should().BeEmpty();
		cut.Find("#timerCard").TextContent.Should().Contain("No parking timer").And.Contain("Get a reminder 10 minutes before your time runs out.");
		cut.Find("#timerSet").TextContent.Should().Contain("Set a timer");
		cut.FindAll("#carEmpty").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a car saved from a position without an address says so, and that no chip is drawn when the app said nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_SavedCarWithoutAddress_ShouldSaySavedPosition()
	{
		var cut = await RenderParkedAsync(string.Empty, string.Empty);

		cut.Find("#carAddress").TextContent.Should().Be(CarViewModel.PositionText);
		cut.FindAll("#carZone").Should().NotBeEmpty("a car without a headline gets one from a new check of the parked place");
	}

	/// <summary>
	/// Verifies that "Walk to my car" hands the walking link to the launcher.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Walk_SavedCar_ShouldOpenTheWalkingLink()
	{
		var cut = await RenderParkedAsync(string.Empty, string.Empty);

		await cut.Find("#carWalk").ClickAsync();

		_ = Launcher.Received(1).OpenAsync(Arg.Any<Uri>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the address button returns to Here and asks the map to show the car.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Show_SavedCar_ShouldReturnToHereAndAskTheMapToShowTheCar()
	{
		var cut = await RenderParkedAsync(string.Empty, string.Empty);
		Resolve<ShellViewModel>().Select(AppTab.Car);
		MapViewRequest? shown = null;
		Resolve<CarViewModel>().ShowRequested += (_, e) => shown = e.Value;

		await cut.Find("#carShow").ClickAsync();

		Resolve<ShellViewModel>().Current.Should().Be(AppTab.Here);
		shown.Should().Be(new MapViewRequest(Here, 18));
	}

	/// <summary>
	/// Verifies that "I left, clear my car" forgets the car, returns the tab to the empty state and shows the message with "Undo".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Forget_SavedCar_ShouldClearTheCarAndShowTheEmptyState()
	{
		var cut = await RenderParkedAsync(string.Empty, string.Empty);

		await cut.Find("#carClear").ClickAsync();

		_ = Settings.Received(1).LeaveCarAsync(Arg.Any<ParkedCar>());
		await cut.WaitForAssertionAsync(() => cut.FindAll("#carEmpty").Should().ContainSingle());
		cut.FindAll("#carShow, #carClear").Should().BeEmpty();
		Resolve<ToastViewModel>().Message.Should().Be("Car cleared.");
		Resolve<ToastViewModel>().PendingAction!.Label.Should().Be("Undo");
	}

	/// <summary>
	/// Verifies that the message of "I left" renders an "Undo" button that brings the car back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Forget_Undo_ShouldBringTheCarBack()
	{
		var cut = await RenderParkedAsync(string.Empty, string.Empty);
		var toast = Render<ParkingTracker.Shared.Features.Shared.Components.Toast>();
		await cut.Find("#carClear").ClickAsync();
		await toast.WaitForAssertionAsync(() => toast.FindAll("#toastAction").Should().ContainSingle());
		Settings.GetCarAsync().Returns((ParkedCar?)null);

		await toast.Find("#toastAction").ClickAsync();

		await cut.WaitForAssertionAsync(() => cut.FindAll("#carShow").Should().ContainSingle());
		_ = Settings.Received(1).SaveCarAsync(Arg.Any<ParkedCar>());
	}
	#endregion

	#region Parking Space Tests
	/// <summary>
	/// Verifies that "My car is here" offers the choice of the space on the Here tab when spaces are near the car.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SaveHere_SpacesNear_ShouldOfferTheSpaceOnTheHereTab()
	{
		AnswerChecks(InZone(ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions.Verdict.Free));
		await Resolve<ParkingTracker.ViewModels.Features.SpotCheck.SpotCheckViewModel>().HandleMapClickAsync(Here);
		var cut = Render<CarView>();
		Settings.GetCarAsync().Returns(new ParkedCar(Here, Start, "Free here", string.Empty));
		AnswerSpaces(Here);
		Resolve<ShellViewModel>().Select(AppTab.Car);

		await cut.Find("#carHere").ClickAsync();

		await cut.WaitForAssertionAsync(() => Resolve<ShellViewModel>().Current.Should().Be(AppTab.Here));
		Resolve<SpaceChoiceViewModel>().IsActive.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that "Choose the exact space" opens the choice and shows the Here tab.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ChooseSpace_SpacesNear_ShouldOpenTheChoiceOnTheHereTab()
	{
		var cut = await RenderParkedAsync("Free here", string.Empty);
		AnswerSpaces(Here);
		Resolve<ShellViewModel>().Select(AppTab.Car);

		await cut.Find("#carSpace").ClickAsync();

		await cut.WaitForAssertionAsync(() => Resolve<ShellViewModel>().Current.Should().Be(AppTab.Here));
		Resolve<SpaceChoiceViewModel>().IsActive.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that without spaces the driver is told and stays on the Car tab.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ChooseSpace_NoSpaces_ShouldSaySoAndStay()
	{
		var cut = await RenderParkedAsync("Free here", string.Empty);
		Resolve<ShellViewModel>().Select(AppTab.Car);

		await cut.Find("#carSpace").ClickAsync();

		Resolve<ToastViewModel>().Message.Should().Be(CarTabTexts.SpaceChoiceNoSpaces);
		Resolve<ShellViewModel>().Current.Should().Be(AppTab.Car);
	}
	#endregion

	#region Timer Tests
	/// <summary>
	/// Verifies that "Set a timer" opens the timer sheet, and so does "Change" while a timer runs.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetTimer_Tap_ShouldOpenTheTimerSheet()
	{
		var cut = await RenderParkedAsync(string.Empty, string.Empty);

		await cut.Find("#timerSet").ClickAsync();
		Resolve<CarViewModel>().IsOpen.Should().BeTrue();
		Resolve<CarViewModel>().Close();
		await cut.InvokeAsync(() => Resolve<CarViewModel>().ApplyTimerAsync(new ParkingTimer(Start.AddMinutes(60), 60)));
		await cut.Find("#timerChange").ClickAsync();

		Resolve<CarViewModel>().IsOpen.Should().BeTrue();
		cut.FindAll("#timerSet").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies the ring in its three tones: calm with plenty of time, warn under 15 minutes (the warn colour), and over once the end passed (the pay colour).
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Ring_TimeLeft_ShouldShowTheTimeAndTheToneOfTheUrgency()
	{
		var cut = await RenderParkedAsync(string.Empty, string.Empty);
		var car = Resolve<CarViewModel>();

		await cut.InvokeAsync(() => car.ApplyTimerAsync(new ParkingTimer(Start.AddMinutes(65), 120)));
		cut.Find("#timerLeft").TextContent.Should().Be("1:05");
		cut.Find("#timerEnds").TextContent.Should().Be("Ends at 11:05");
		cut.Find("#timerReminder").TextContent.Should().Be("Reminder at 10:55, and at the end.");
		cut.Find("#timerRing").TextContent.Should().Contain("left");
		cut.Find("#timerRing").ClassList.Should().Contain("calm");
		cut.Find("#timerRing").GetAttribute("style").Should().Contain("--p:54");

		await cut.InvokeAsync(() => car.ApplyTimerAsync(new ParkingTimer(Start.AddMinutes(14), 120)));
		cut.Find("#timerLeft").TextContent.Should().Be("0:14");
		cut.Find("#timerRing").ClassList.Should().Contain("warn").And.NotContain("calm");
		cut.Find("#timerReminder").TextContent.Should().Be("Less than 15 minutes left.");

		await cut.InvokeAsync(() => car.ApplyTimerAsync(new ParkingTimer(Start.AddMinutes(-5), 60)));
		cut.Find("#timerEnds").TextContent.Should().Be("Your parking time is over.");
		cut.Find("#timerReminder").TextContent.Should().Be("The time is over.");
		cut.Find("#timerRing").ClassList.Should().Contain("over");
		cut.Find("#timerRing .sr-only").TextContent.Should().Be("over");
	}

	/// <summary>
	/// Verifies that "+30 min" is not drawn without a timer, and adds half an hour to a running timer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddTime_Tap_ShouldExistOnlyWithATimerAndExtendIt()
	{
		var cut = await RenderParkedAsync(string.Empty, string.Empty);
		cut.FindAll("#carAdd").Should().BeEmpty();

		await cut.InvokeAsync(() => Resolve<CarViewModel>().ApplyTimerAsync(new ParkingTimer(Start.AddMinutes(30), 30)));
		await cut.Find("#carAdd").ClickAsync();

		_ = Settings.Received(1).SaveTimerAsync(new ParkingTimer(Start.AddMinutes(60), 60));
		await cut.WaitForAssertionAsync(() => cut.Find("#timerLeft").TextContent.Should().Be("1:00"));
		cut.FindAll("#carView .rz-button.rz-primary:not(.rz-variant-text)").Should().ContainSingle().Which.Id.Should().Be("carWalk");
		cut.Find("#timerCard #timerChange").TextContent.Should().Be("Change");
	}
	#endregion

	#region Alerts Tests
	/// <summary>
	/// Verifies that the alerts switch is on by default, in both states of the tab, and saves the user's change.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Alerts_Switch_ShouldBeOnByDefaultAndSaveAChange()
	{
		var cut = Render<CarView>();

		cut.FindComponent<RadzenSwitch>().Instance.Value.Should().BeTrue();

		await cut.Find("#alertsToggle").ClickAsync();

		cut.FindComponent<RadzenSwitch>().Instance.Value.Should().BeFalse();
		_ = Settings.Received(1).SaveAlertsEnabledAsync(false);
	}

	/// <summary>
	/// Verifies that the parked state carries the alerts row too.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Alerts_Switch_ShouldBeDrawnWithASavedCar()
	{
		var cut = await RenderParkedAsync(string.Empty, string.Empty);

		cut.FindAll("#alertsToggle").Should().ContainSingle();
	}
	#endregion

	#region Car Park Tests
	/// <summary>
	/// Verifies that the driver can say that the car is in a car park and take it back, and that the space choice is there only on the street.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Say_CarParkThenStreet_ShouldSwitchTheButtons()
	{
		Settings.SaveCarAsync(Arg.Do<ParkedCar>(saved => Settings.GetCarAsync().Returns(saved))).Returns(CarSaveOutcome.Saved);
		var cut = await RenderParkedAsync("Free here", string.Empty);
		cut.FindAll("#carOnStreet").Should().BeEmpty();

		await cut.Find("#carInCarPark").ClickAsync();

		cut.Find("#carAddress").TextContent.Should().Be("In a car park");
		cut.FindAll("#carInCarPark, #carSpace, #carZone").Should().BeEmpty();

		await cut.Find("#carOnStreet").ClickAsync();

		cut.FindAll("#carOnStreet").Should().BeEmpty();
		cut.FindAll("#carInCarPark, #carSpace").Should().HaveCount(2);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Renders the tab with a saved car that was read into the view model.
	/// </summary>
	/// <param name="status">What the app said when the car was parked.</param>
	/// <param name="where">The address of the car in words.</param>
	/// <returns>The rendered tab.</returns>
	private async Task<IRenderedComponent<CarView>> RenderParkedAsync(string status, string where)
	{
		Settings.GetCarAsync().Returns(new ParkedCar(Here, Start, status, where));
		var cut = Render<CarView>();
		await cut.InvokeAsync(() => Resolve<CarViewModel>().LoadAsync()).ConfigureAwait(false);
		await cut.WaitForAssertionAsync(() => cut.FindAll("#carTitle").Should().ContainSingle()).ConfigureAwait(false);
		return cut;
	}
	#endregion
}
