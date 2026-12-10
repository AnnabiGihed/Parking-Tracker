using NSubstitute;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Domain.Features.Cards.ValueObjects;
using ParkingTracker.Domain.Features.Cards.ValueObjects.Validity;
using ParkingTracker.ViewModels.Features.FirstRun;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.ViewModels.Tests.Features.FirstRun;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="FirstRunViewModel"/>: the flow runs only for a user without a card who did not see the earlier
///              welcome (the same "seen" flag), the steps follow Welcome, Location and Card with "Skip", "Not now" and an allowed
///              location leaving steps out, "Back" and the back button return to the step before, and the flow ends for good with
///              "Start parking" or "I don't have a card".
/// </summary>
public sealed class FirstRunViewModelTests
{
	#region Start Tests
	/// <summary>
	/// Verifies that the flow starts on the first step without a card on a first launch and reads the permissions.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_FirstLaunchWithoutCard_ShouldShowTheFirstStepAndReadThePermissions()
	{
		using var ui = new UiFixture();

		await ui.FirstRun.StartAsync();

		ui.FirstRun.IsActive.Should().BeTrue();
		ui.FirstRun.Step.Should().Be(FirstRunStep.Welcome);
		ui.FirstRun.CanGoBack.Should().BeFalse();
		await ui.Permissions.Received(1).GetStatusAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a user who has a card, or who saw the earlier welcome dialog, is not shown the flow.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_CardOrSeen_ShouldStayInactive()
	{
		using var withCard = new UiFixture();
		withCard.Settings.GetCardAsync().Returns(new ParkingCard("bruxelles", "louise", new CardPeriod(null, null), [], [], []));
		using var seen = new UiFixture();
		seen.Settings.GetWelcomeSeenAsync().Returns(true);

		await withCard.FirstRun.StartAsync();
		await seen.FirstRun.StartAsync();

		withCard.FirstRun.IsActive.Should().BeFalse();
		seen.FirstRun.IsActive.Should().BeFalse();
	}
	#endregion

	#region Step Tests
	/// <summary>
	/// Verifies that "Next" goes to the location step, and "Not now" from there to the card, which opens its form.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Next_ThenNotNow_ShouldGoThroughLocationToTheCard()
	{
		using var ui = new UiFixture();
		await ui.FirstRun.StartAsync();

		await ui.FirstRun.NextAsync();
		ui.FirstRun.Step.Should().Be(FirstRunStep.Location);
		await ui.FirstRun.NotNowAsync();

		ui.FirstRun.Step.Should().Be(FirstRunStep.Card);
		ui.Card.IsOpen.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that "Skip" goes from the first step straight to the card.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Skip_FromTheFirstStep_ShouldGoToTheCard()
	{
		using var ui = new UiFixture();
		await ui.FirstRun.StartAsync();

		await ui.FirstRun.SkipAsync();

		ui.FirstRun.Step.Should().Be(FirstRunStep.Card);
	}

	/// <summary>
	/// Verifies that the location step is left out when the position is already allowed all the time.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Next_WhenLocationIsAllowedAllTheTime_ShouldSkipTheLocationStep()
	{
		using var ui = new UiFixture();
		ui.Permissions.GetStatusAsync(Arg.Any<CancellationToken>()).Returns(new LocationPermissionStatus(PermissionState.Granted, PermissionState.Granted));
		await ui.FirstRun.StartAsync();

		await ui.FirstRun.NextAsync();

		ui.FirstRun.Step.Should().Be(FirstRunStep.Card);
	}

	/// <summary>
	/// Verifies that "Allow location" asks for the permission and goes on to the card once the position is allowed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AllowLocation_WhenGranted_ShouldGoOnToTheCard()
	{
		using var ui = new UiFixture();
		ui.Permissions.GetStatusAsync(Arg.Any<CancellationToken>()).Returns(
			new LocationPermissionStatus(PermissionState.Denied, PermissionState.Denied),
			new LocationPermissionStatus(PermissionState.Denied, PermissionState.Denied),
			new LocationPermissionStatus(PermissionState.Granted, PermissionState.Denied));
		ui.Permissions.RequestForegroundAsync(Arg.Any<CancellationToken>()).Returns(true);
		await ui.FirstRun.StartAsync();
		await ui.FirstRun.NextAsync();

		await ui.FirstRun.AllowLocationAsync();

		await ui.Permissions.Received(1).RequestForegroundAsync(Arg.Any<CancellationToken>());
		ui.FirstRun.Step.Should().Be(FirstRunStep.Card);
	}

	/// <summary>
	/// Verifies that "Allow location" leaves the user on the location step when the position stays refused.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AllowLocation_WhenRefused_ShouldStayOnTheLocationStep()
	{
		using var ui = new UiFixture();
		ui.Permissions.GetStatusAsync(Arg.Any<CancellationToken>()).Returns(new LocationPermissionStatus(PermissionState.Denied, PermissionState.Denied));
		ui.Permissions.RequestForegroundAsync(Arg.Any<CancellationToken>()).Returns(false);
		await ui.FirstRun.StartAsync();
		await ui.FirstRun.NextAsync();

		await ui.FirstRun.AllowLocationAsync();

		ui.FirstRun.Step.Should().Be(FirstRunStep.Location);
	}
	#endregion

	#region Back Tests
	/// <summary>
	/// Verifies that "Back" returns to the step the user came from, also after "Skip".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Back_AfterSkip_ShouldReturnToTheFirstStep()
	{
		using var ui = new UiFixture();
		await ui.FirstRun.StartAsync();
		await ui.FirstRun.SkipAsync();

		await ui.FirstRun.BackAsync();

		ui.FirstRun.Step.Should().Be(FirstRunStep.Welcome);
		ui.FirstRun.CanGoBack.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the back button of the phone is used from the second step on, steps back, and leaves the app on the first step.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task BackButton_ShouldStepBackAndLeaveTheAppOnTheFirstStep()
	{
		using var ui = new UiFixture();
		await ui.FirstRun.StartAsync();
		ui.BackNavigation.CanGoBack.Should().BeFalse();
		await ui.FirstRun.NextAsync();
		ui.BackNavigation.CanGoBack.Should().BeTrue();

		ui.BackNavigation.TryGoBack().Should().BeTrue();

		ui.FirstRun.Step.Should().Be(FirstRunStep.Welcome);
		ui.BackNavigation.CanGoBack.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the back button returns through two steps one after the other.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task BackButton_FromTheCard_ShouldReturnThroughTheLocationStep()
	{
		using var ui = new UiFixture();
		await ui.FirstRun.StartAsync();
		await ui.FirstRun.NextAsync();
		await ui.FirstRun.NotNowAsync();

		ui.BackNavigation.TryGoBack().Should().BeTrue();
		ui.FirstRun.Step.Should().Be(FirstRunStep.Location);
		ui.BackNavigation.TryGoBack().Should().BeTrue();

		ui.FirstRun.Step.Should().Be(FirstRunStep.Welcome);
	}
	#endregion

	#region Finish Tests
	/// <summary>
	/// Verifies that finishing remembers that the flow was seen, ends it and frees the back button.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Finish_ShouldRememberItEndTheFlowAndFreeTheBackButton()
	{
		using var ui = new UiFixture();
		await ui.FirstRun.StartAsync();
		await ui.FirstRun.SkipAsync();

		await ui.FirstRun.FinishAsync();

		ui.FirstRun.IsActive.Should().BeFalse();
		await ui.Settings.Received(1).SaveWelcomeSeenAsync();
		ui.BackNavigation.CanGoBack.Should().BeFalse();
	}
	#endregion
}
