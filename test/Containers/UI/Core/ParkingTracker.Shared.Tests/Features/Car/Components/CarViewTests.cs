using Bunit;
using NSubstitute;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using Radzen.Blazor;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Shared.Features.Car.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.MapLayers;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Shell;

namespace ParkingTracker.Shared.Tests.Features.Car.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for the Car tab (ui-design.md section 5.3): the empty state invites the user to save the spot, a saved car
///              shows its address, time and what the app said with the walk, "+30 min", "I left" and "Show on map" actions, the timer ring
///              shows the time left in the calm, warn and over tones, "Show on map" returns to Here, and the parking alerts switch (on by
///              default) saves a change. The tests of the old car dialog moved here.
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
		cut.Find("#carInfo").TextContent.Should().Be(CarViewModel.EmptyText);
		cut.FindAll("#carWalk, #carAdd, #carClear, #carShow, #timerRing, #timerSet").Should().BeEmpty();
		cut.Find("#carHere").ClassList.Should().Contain("rz-primary");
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
	/// Verifies that a saved car shows its title, address, time, what the app said and its four actions, with "Walk to my car" the only primary button.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_SavedCar_ShouldShowItsStateAndActions()
	{
		var cut = await RenderParkedAsync("Free here", "Rue de la Loi 1");

		cut.Find("#carTitle").TextContent.Should().Be("Your car");
		cut.Find("#carAddress").TextContent.Should().Be("Rue de la Loi 1");
		cut.Find("#carInfo").TextContent.Should().Be("Parked 17/11/2026 10:00");
		cut.Find("#carZone").TextContent.Should().Be("Free here");
		cut.Find("#carWalk").TextContent.Should().Contain("Walk to my car");
		cut.Find("#carAdd").TextContent.Should().Be("+30 min");
		cut.Find("#carClear").TextContent.Should().Be("I left");
		cut.Find("#carShow").TextContent.Should().Be("Show on map");
		cut.FindAll("#carView .rz-button.rz-primary:not(.rz-variant-text)").Should().ContainSingle().Which.Id.Should().Be("carWalk");
		cut.FindAll("#timerRing").Should().BeEmpty();
		cut.Find("#timerSet").TextContent.Should().Contain("Set a parking timer");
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
		cut.FindAll("#carZone").Should().BeEmpty();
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
	/// Verifies that "Show on map" returns to Here and asks the map to show the car.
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
	/// Verifies that "I left" forgets the car and the tab returns to the empty state.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Forget_SavedCar_ShouldClearTheCarAndShowTheEmptyState()
	{
		var cut = await RenderParkedAsync(string.Empty, string.Empty);

		await cut.Find("#carClear").ClickAsync();

		_ = Settings.Received(1).ClearCarAsync();
		await cut.WaitForAssertionAsync(() => cut.FindAll("#carEmpty").Should().ContainSingle());
		cut.FindAll("#carShow, #carClear").Should().BeEmpty();
	}
	#endregion

	#region Timer Tests
	/// <summary>
	/// Verifies that "Set a parking timer" opens the timer sheet, and so does "Change timer" while a timer runs.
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
		cut.Find("#timerUntil").TextContent.Should().Be("Until 11:05");
		cut.Find("#timerRing").ClassList.Should().Contain("calm");
		cut.Find("#timerRing").GetAttribute("style").Should().Contain("--p:54");

		await cut.InvokeAsync(() => car.ApplyTimerAsync(new ParkingTimer(Start.AddMinutes(14), 120)));
		cut.Find("#timerLeft").TextContent.Should().Be("0:14");
		cut.Find("#timerRing").ClassList.Should().Contain("warn").And.NotContain("calm");

		await cut.InvokeAsync(() => car.ApplyTimerAsync(new ParkingTimer(Start.AddMinutes(-5), 60)));
		cut.Find("#timerUntil").TextContent.Should().Be(ParkingTimer.EndText);
		cut.Find("#timerRing").ClassList.Should().Contain("over");
		cut.Find("#timerRing .sr-only").TextContent.Should().Be("over");
	}

	/// <summary>
	/// Verifies that "+30 min" adds half an hour to the running timer, and starts a timer of that length when none runs.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AddTime_Tap_ShouldExtendOrStartATimer()
	{
		var cut = await RenderParkedAsync(string.Empty, string.Empty);

		await cut.Find("#carAdd").ClickAsync();
		_ = Settings.Received(1).SaveTimerAsync(new ParkingTimer(Start.AddMinutes(30), 30));

		await cut.Find("#carAdd").ClickAsync();
		_ = Settings.Received(1).SaveTimerAsync(new ParkingTimer(Start.AddMinutes(60), 60));
		await cut.WaitForAssertionAsync(() => cut.Find("#timerLeft").TextContent.Should().Be("1:00"));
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
