using NSubstitute;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.ViewModels.Features.Shell;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.ViewModels.Tests.Features.Shell;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="LaunchRequestRouter"/>: the "Start timer" action of the parking alert opens the Car tab with the
///              timer sheet and "Choose space" opens the choice of the parking space on the Here tab, whether the request came before the
///              screen was ready or while it is shown, and only once.
/// </summary>
public sealed class LaunchRequestRouterTests
{
	#region Start Tests
	/// <summary>
	/// Verifies that a request that was pending before the screen started opens the timer when the router starts.
	/// </summary>
	[Fact]
	public void Start_WithAPendingRequest_ShouldOpenTheCarTabWithTheTimerSheet()
	{
		using var ui = new UiFixture();
		var requests = Substitute.For<ILaunchRequests>();
		requests.TakeTimerRequest().Returns(true, false);
		using var tabs = new ShellViewModel(ui.BackNavigation);
		using var router = new LaunchRequestRouter(requests, tabs, ui.Car, ui.SpaceChoice);

		router.Start();

		tabs.Current.Should().Be(AppTab.Car);
		ui.Car.IsOpen.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that nothing opens when no request is pending.
	/// </summary>
	[Fact]
	public void Start_WithoutARequest_ShouldLeaveTheScreenAlone()
	{
		using var ui = new UiFixture();
		var requests = Substitute.For<ILaunchRequests>();
		requests.TakeTimerRequest().Returns(false);
		using var tabs = new ShellViewModel(ui.BackNavigation);
		using var router = new LaunchRequestRouter(requests, tabs, ui.Car, ui.SpaceChoice);

		router.Start();

		tabs.Current.Should().Be(AppTab.Here);
		ui.Car.IsOpen.Should().BeFalse();
	}
	#endregion

	#region Space Choice Tests
	/// <summary>
	/// Verifies that a request pending at start opens the choice on the Here tab, although the screen has not read the car yet.
	/// </summary>
	[Fact]
	public void Start_WithAPendingSpaceRequest_ShouldOpenTheChoiceOnTheHereTab()
	{
		using var ui = SavedCarWithSpaces();
		var requests = Substitute.For<ILaunchRequests>();
		requests.TakeSpaceChoiceRequest().Returns(true, false);
		using var tabs = new ShellViewModel(ui.BackNavigation);
		tabs.Select(AppTab.Car);
		using var router = new LaunchRequestRouter(requests, tabs, ui.Car, ui.SpaceChoice);

		router.Start();

		ui.Car.Car.Should().BeNull();
		ui.SpaceChoice.IsActive.Should().BeTrue();
		tabs.Current.Should().Be(AppTab.Here);
	}

	/// <summary>
	/// Verifies that a request while shown opens the choice, that a later "Start timer" closes it, and that a disposed router listens no more.
	/// </summary>
	[Fact]
	public void SpaceChoiceRequested_WhileShown_ShouldOpenTheChoiceUntilDisposed()
	{
		using var ui = SavedCarWithSpaces();
		var requests = Substitute.For<ILaunchRequests>();
		using var tabs = new ShellViewModel(ui.BackNavigation);
		var router = new LaunchRequestRouter(requests, tabs, ui.Car, ui.SpaceChoice);
		router.Start();

		requests.TakeSpaceChoiceRequest().Returns(true);
		requests.SpaceChoiceRequested += Raise.Event();
		ui.SpaceChoice.IsActive.Should().BeTrue();

		requests.TakeTimerRequest().Returns(true);
		requests.TimerRequested += Raise.Event();
		ui.SpaceChoice.IsActive.Should().BeFalse();
		tabs.Current.Should().Be(AppTab.Car);

		router.Dispose();
		requests.SpaceChoiceRequested += Raise.Event();
		ui.SpaceChoice.IsActive.Should().BeFalse();
	}
	#endregion

	#region Widget Tests
	/// <summary>
	/// Verifies that a tap on the home screen widget opens the Car tab without the timer sheet, pending at start or while shown.
	/// </summary>
	/// <param name="whileShown">Whether the request comes after the router started.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void CarRequest_ShouldOpenTheCarTabOnce(bool whileShown)
	{
		using var ui = new UiFixture();
		var requests = Substitute.For<ILaunchRequests>();
		requests.TakeCarRequest().Returns(!whileShown, false);
		using var tabs = new ShellViewModel(ui.BackNavigation);
		using var router = new LaunchRequestRouter(requests, tabs, ui.Car, ui.SpaceChoice);

		router.Start();
		if (whileShown)
		{
			requests.TakeCarRequest().Returns(true);
			requests.CarRequested += Raise.Event();
		}

		tabs.Current.Should().Be(AppTab.Car);
		ui.Car.IsOpen.Should().BeFalse();
	}
	#endregion

	#region Event Tests
	/// <summary>
	/// Verifies that a request that arrives while the screen is shown opens the timer, and that a disposed router listens no more.
	/// </summary>
	[Fact]
	public void TimerRequested_WhileShown_ShouldOpenTheTimerUntilDisposed()
	{
		using var ui = new UiFixture();
		var requests = Substitute.For<ILaunchRequests>();
		requests.TakeTimerRequest().Returns(false);
		using var tabs = new ShellViewModel(ui.BackNavigation);
		var router = new LaunchRequestRouter(requests, tabs, ui.Car, ui.SpaceChoice);
		router.Start();

		requests.TakeTimerRequest().Returns(true);
		requests.TimerRequested += Raise.Event();
		tabs.Current.Should().Be(AppTab.Car);
		ui.Car.IsOpen.Should().BeTrue();

		ui.Car.Close();
		tabs.Select(AppTab.Here);
		router.Dispose();
		requests.TimerRequested += Raise.Event();

		ui.Car.IsOpen.Should().BeFalse();
		tabs.Current.Should().Be(AppTab.Here);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the fixture with a saved car and a space near it.
	/// </summary>
	/// <returns>The fixture.</returns>
	private static UiFixture SavedCarWithSpaces()
	{
		var ui = new UiFixture(settings => settings.GetCarAsync().Returns(new ParkedCar(UiFixture.Here, UiFixture.Start, "Paid parking", string.Empty)));
		ui.AnswerSpaces(UiFixture.Here);
		return ui;
	}
	#endregion
}
