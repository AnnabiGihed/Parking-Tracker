using Bunit;
using NSubstitute;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Shared.Features.Shell.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Shell;

namespace ParkingTracker.Shared.Tests.Features.Shell.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for the tab bar (ui-design.md section 4.2): four tabs with their ids, roles and <c>aria-selected</c>, a tap
///              selects a tab, the badge of the Car tab is hidden without a car, a dot with "car saved" for a car, and the time left with
///              "left" or "over" for a timer (the words the emulator test waits for), and the accessible name of the Car tab says the time
///              left in words.
/// </summary>
public sealed class TabBarTests : UiTestContext
{
	#region Structure Tests
	/// <summary>
	/// Verifies the tab list, the ids, the roles and the selected tab.
	/// </summary>
	[Fact]
	public void Render_Default_ShouldShowFourTabsWithHereSelected()
	{
		var cut = Render<TabBar>();

		cut.Find("#tabBar [role=tablist]").Should().NotBeNull();
		var tabs = cut.FindAll("[role=tab]");
		tabs.Select(tab => tab.Id).Should().Equal("tabHere", "tabCar", "tabPlaces", "tabAccount");
		cut.FindAll("[role=tab] .tab-label").Select(label => label.TextContent.Trim()).Should().Equal("Here", "Car", "Places", "Account");
		tabs.Select(tab => tab.GetAttribute("aria-selected")).Should().Equal("true", "false", "false", "false");
		cut.FindAll("#tabBar svg").Should().HaveCount(4);
	}

	/// <summary>
	/// Verifies that a tap selects the tab, moves <c>aria-selected</c> and that the bar can be hidden.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Click_Tab_ShouldSelectItAndMoveAriaSelected()
	{
		var cut = Render<TabBar>();

		await cut.Find("#tabAccount").ClickAsync();

		Resolve<ShellViewModel>().Current.Should().Be(AppTab.Account);
		cut.Find("#tabAccount").GetAttribute("aria-selected").Should().Be("true");
		cut.Find("#tabHere").GetAttribute("aria-selected").Should().Be("false");
		cut.Find("#tabBar").ClassList.Should().NotContain("hidden");

		cut.Render(parameters => parameters.Add(bar => bar.Hidden, true));

		cut.Find("#tabBar").ClassList.Should().Contain("hidden");
	}
	#endregion

	#region Badge Tests
	/// <summary>
	/// Verifies that the badge is hidden while no car is saved and the name of the tab is plain "Car".
	/// </summary>
	[Fact]
	public void Badge_NoCar_ShouldBeHidden()
	{
		var cut = Render<TabBar>();

		cut.Find("#carChip").ClassList.Should().Contain("hidden");
		cut.Find("#tabCar").GetAttribute("aria-label").Should().Be("Car");
	}

	/// <summary>
	/// Verifies that a saved car without a timer shows a dot with the hidden words "car saved".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Badge_CarWithoutTimer_ShouldBeADotWithCarSaved()
	{
		Settings.GetCarAsync().Returns(new ParkedCar(Here, Start, "PAY", string.Empty));
		var cut = Render<TabBar>();

		await cut.InvokeAsync(() => Resolve<CarViewModel>().LoadAsync());

		var badge = cut.Find("#carChip");
		badge.ClassList.Should().Contain("dot").And.NotContain("hidden");
		badge.TextContent.Trim().Should().Be("car saved");
		badge.QuerySelector(".sr-only").Should().NotBeNull();
		cut.Find("#tabCar").GetAttribute("aria-label").Should().Be("Car, saved");
	}

	/// <summary>
	/// Verifies that a running timer shows the short time left with the hidden word "left" (the emulator test reads <c>/left|over/</c>).
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Badge_TimerRuns_ShouldShowTheTimeLeftAndTheWordLeft()
	{
		Settings.GetCarAsync().Returns(new ParkedCar(Here, Start, string.Empty, string.Empty));
		var cut = Render<TabBar>();

		await cut.InvokeAsync(() => Resolve<CarViewModel>().ApplyTimerAsync(new ParkingTimer(Start.AddMinutes(28), 60)));

		var badge = cut.Find("#carChip");
		badge.ClassList.Should().NotContain("hidden").And.NotContain("dot");
		badge.TextContent.Should().MatchRegex("0:28").And.MatchRegex("left");
		badge.ClassList.Should().NotContain("warn").And.NotContain("over");
		cut.Find("#tabCar").GetAttribute("aria-label").Should().Be("Car, 28 minutes left");
	}

	/// <summary>
	/// Verifies that a timer that ended shows the time over with the hidden word "over" in the pay tone.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Badge_TimerEnded_ShouldSayOver()
	{
		Settings.GetCarAsync().Returns(new ParkedCar(Here, Start, string.Empty, string.Empty));
		Settings.GetTimerAsync().Returns(new ParkingTimer(Start.AddMinutes(30), 30));
		var cut = Render<TabBar>();

		Clock.Advance(TimeSpan.FromMinutes(31));
		await cut.InvokeAsync(() => Resolve<CarViewModel>().LoadAsync());

		var badge = cut.Find("#carChip");
		badge.TextContent.Should().MatchRegex("over");
		badge.ClassList.Should().Contain("over");
		cut.Find("#tabCar").GetAttribute("aria-label").Should().Be("Car, time is over");
	}

	/// <summary>
	/// Verifies that a timer that ended without a saved car shows no badge, so that no red "0:00" sits beside the empty state.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Badge_TimerEndedWithoutCar_ShouldBeHidden()
	{
		Settings.GetTimerAsync().Returns(new ParkingTimer(Start.AddMinutes(30), 30));
		var cut = Render<TabBar>();

		Clock.Advance(TimeSpan.FromMinutes(31));
		await cut.InvokeAsync(() => Resolve<CarViewModel>().LoadAsync());

		cut.Find("#carChip").ClassList.Should().Contain("hidden");
	}

	/// <summary>
	/// Verifies that more than 15 minutes left is drawn in the calm tone, without the warn or over class.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Badge_PlentyOfTime_ShouldBeCalm()
	{
		Settings.GetCarAsync().Returns(new ParkedCar(Here, Start, string.Empty, string.Empty));
		var cut = Render<TabBar>();

		await cut.InvokeAsync(() => Resolve<CarViewModel>().ApplyTimerAsync(new ParkingTimer(Start.AddMinutes(65), 120)));

		cut.Find("#carChip").TextContent.Should().Contain("1:05");
		cut.Find("#carChip").ClassList.Should().NotContain("warn").And.NotContain("over");
		cut.Find("#tabCar").GetAttribute("aria-label").Should().Be("Car, 1 hour 5 minutes left");
	}
	#endregion
}
