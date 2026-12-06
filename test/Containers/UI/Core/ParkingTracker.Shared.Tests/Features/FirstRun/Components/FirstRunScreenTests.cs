using Bunit;
using NSubstitute;
using Radzen.Blazor;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Shared.Features.FirstRun.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.FirstRun;
using ParkingTracker.ViewModels.Features.Shared;

namespace ParkingTracker.Shared.Tests.Features.FirstRun.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for <see cref="FirstRunScreen"/> (ui-design.md screens 2 to 4): four benefit rows and "Next" and "Skip" on
///              the first step, the location step with "Allow location" through the permission flow and "Not now", the card step on the
///              <c>CardForm</c> with "Start parking" and "I don't have a card", the three-dot indicator, and "Back".
/// </summary>
public sealed class FirstRunScreenTests : UiTestContext
{
	#region Test Infrastructure
	/// <summary>
	/// Renders the screen after the flow started.
	/// </summary>
	/// <returns>The rendered screen.</returns>
	private async Task<IRenderedComponent<FirstRunScreen>> RenderStartedAsync()
	{
		Settings.GetWelcomeSeenAsync().Returns(false);
		var cut = Render<FirstRunScreen>();
		await cut.InvokeAsync(() => Resolve<FirstRunViewModel>().StartAsync()).ConfigureAwait(false);
		return cut;
	}
	#endregion

	#region Welcome Step Tests
	/// <summary>
	/// Verifies the first step: the title, four benefit rows, "Next" and "Skip", the indicator on the first dot and no "Back".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_FirstStep_ShouldShowFourBenefitsNextSkipAndTheIndicator()
	{
		var cut = await RenderStartedAsync();

		cut.Find("h1").TextContent.Should().Be("Park free with your residents' card");
		cut.FindAll("#firstRunBenefits .row").Should().HaveCount(4);
		cut.Find("#firstRunNext").TextContent.Should().Be("Next");
		cut.Find("#firstRunNext").ClassList.Should().Contain("rz-button");
		cut.Find("#firstRunSkip").TextContent.Should().Be("Skip");
		cut.FindAll("#firstRunBack").Should().BeEmpty();
		cut.FindAll("#firstRunSteps .step-dot").Should().HaveCount(3);
		cut.FindAll("#firstRunSteps .step-dot.on").Should().ContainSingle();
		cut.Find("#firstRunSteps").GetAttribute("aria-label").Should().Be("Step 1 of 3");
	}

	/// <summary>
	/// Verifies that "Skip" goes to the card step.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Skip_Tap_ShouldGoToTheCardStep()
	{
		var cut = await RenderStartedAsync();

		await cut.Find("#firstRunSkip").ClickAsync();

		cut.FindAll("#cardForm").Should().HaveCount(1);
		cut.Find("#firstRunSteps").GetAttribute("aria-label").Should().Be("Step 3 of 3");
	}
	#endregion

	#region Location Step Tests
	/// <summary>
	/// Verifies that "Next" shows the location step with the three steps Android shows, "Allow location" and "Not now".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Next_Tap_ShouldShowTheLocationStep()
	{
		var cut = await RenderStartedAsync();

		await cut.Find("#firstRunNext").ClickAsync();

		cut.FindAll("#firstRunAndroidSteps li").Should().HaveCount(3);
		cut.Find("#firstRunAllow").TextContent.Should().Be("Allow location");
		cut.Find("#firstRunNotNow").TextContent.Should().Be("Not now");
		cut.Find("#firstRunBack").GetAttribute("aria-label").Should().Be("Back");
	}

	/// <summary>
	/// Verifies that the location step is skipped when the position is already allowed all the time.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Next_WhenAlreadyGranted_ShouldGoToTheCardStep()
	{
		Permissions.GetStatusAsync(Arg.Any<CancellationToken>()).Returns(new LocationPermissionStatus(PermissionState.Granted, PermissionState.Granted));
		var cut = await RenderStartedAsync();

		await cut.Find("#firstRunNext").ClickAsync();

		cut.FindAll("#firstRunAllow").Should().BeEmpty();
		cut.FindAll("#cardForm").Should().HaveCount(1);
	}

	/// <summary>
	/// Verifies that "Allow location" goes through the permission flow and, once the position is allowed, on to the card.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Allow_Tap_ShouldAskForTheForegroundPermissionThenShowTheCard()
	{
		Permissions.GetStatusAsync(Arg.Any<CancellationToken>()).Returns(
			new LocationPermissionStatus(PermissionState.Denied, PermissionState.Denied),
			new LocationPermissionStatus(PermissionState.Denied, PermissionState.Denied),
			new LocationPermissionStatus(PermissionState.Granted, PermissionState.Denied));
		Permissions.RequestForegroundAsync(Arg.Any<CancellationToken>()).Returns(true);
		var cut = await RenderStartedAsync();
		await cut.Find("#firstRunNext").ClickAsync();

		await cut.Find("#firstRunAllow").ClickAsync();

		await Permissions.Received(1).RequestForegroundAsync(Arg.Any<CancellationToken>());
		cut.FindAll("#cardForm").Should().HaveCount(1);
	}

	/// <summary>
	/// Verifies that "Not now" goes to the card without asking, and "Back" returns to the location step.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task NotNow_Tap_ShouldGoToTheCardWithoutAskingAndBackReturns()
	{
		var cut = await RenderStartedAsync();
		await cut.Find("#firstRunNext").ClickAsync();

		await cut.Find("#firstRunNotNow").ClickAsync();
		await Permissions.DidNotReceive().RequestForegroundAsync(Arg.Any<CancellationToken>());
		cut.FindAll("#cardForm").Should().HaveCount(1);
		await cut.Find("#firstRunBack").ClickAsync();

		cut.FindAll("#firstRunAllow").Should().HaveCount(1);
	}
	#endregion

	#region Card Step Tests
	/// <summary>
	/// Verifies the card step: the scan button, "or enter it", "Start parking" and "I don't have a card".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CardStep_ShouldShowScanEnterHintStartParkingAndNoCard()
	{
		var cut = await RenderStartedAsync();
		await cut.Find("#firstRunSkip").ClickAsync();

		cut.Find("#scanBtn").Should().NotBeNull();
		cut.Find("#cardEnterHint").TextContent.Should().Be("or enter it");
		cut.Find("#cardForm button[type=submit]").TextContent.Should().Be("Start parking");
		cut.Find("#firstRunNoCard").TextContent.Should().Be("I don't have a card");
		cut.FindComponents<RadzenButton>().Should().NotBeEmpty();
	}

	/// <summary>
	/// Verifies that "I don't have a card" ends the flow without saving a card.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task NoCard_Tap_ShouldEndTheFlowWithoutACard()
	{
		var cut = await RenderStartedAsync();
		await cut.Find("#firstRunSkip").ClickAsync();

		await cut.Find("#firstRunNoCard").ClickAsync();

		Resolve<FirstRunViewModel>().IsActive.Should().BeFalse();
		_ = Settings.Received(1).SaveWelcomeSeenAsync();
		await Settings.DidNotReceive().SaveCardAsync(Arg.Any<ParkingTracker.Domain.Features.Cards.ValueObjects.ParkingCard>());
	}

	/// <summary>
	/// Verifies that "Start parking" with a complete form saves the card and ends the flow.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StartParking_WithACompleteForm_ShouldSaveTheCardAndEndTheFlow()
	{
		var cut = await RenderStartedAsync();
		await cut.Find("#firstRunSkip").ClickAsync();
		var card = Resolve<ParkingTracker.ViewModels.Features.Card.CardViewModel>();
		card.ValidFrom = "2026-01-01";
		card.ValidTo = "2027-01-01";

		await cut.Find("#cardForm").SubmitAsync();

		await Settings.Received(1).SaveCardAsync(Arg.Any<ParkingTracker.Domain.Features.Cards.ValueObjects.ParkingCard>());
		Resolve<FirstRunViewModel>().IsActive.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that "Start parking" with an incomplete form shows the error and keeps the flow on the card step.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StartParking_WithoutDates_ShouldKeepTheFlowOnTheCardStep()
	{
		var cut = await RenderStartedAsync();
		await cut.Find("#firstRunSkip").ClickAsync();

		await cut.Find("#cardForm").SubmitAsync();

		Resolve<FirstRunViewModel>().IsActive.Should().BeTrue();
		cut.Find("#cardForm [role=alert]").TextContent.Should().Contain("Enter the dates");
	}
	#endregion
}
