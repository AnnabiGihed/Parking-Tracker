using NSubstitute;
using ParkingTracker.ViewModels.Features.Shell;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.ViewModels.Tests.Features.Shell;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="LaunchRequestRouter"/>: the "Start timer" action of the parking alert opens the Car tab with the
///              timer sheet, whether the request came before the screen was ready or while it is shown, and only once.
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
		using var router = new LaunchRequestRouter(requests, tabs, ui.Car);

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
		using var router = new LaunchRequestRouter(requests, tabs, ui.Car);

		router.Start();

		tabs.Current.Should().Be(AppTab.Here);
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
		var router = new LaunchRequestRouter(requests, tabs, ui.Car);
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
}
