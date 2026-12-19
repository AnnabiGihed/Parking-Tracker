using Bunit;
using NSubstitute;
using ParkingTracker.Application.Features.Availability.Models;
using ParkingTracker.Application.Features.Availability.Services;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Shared.Features.Availability.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Availability;
using ParkingTracker.ViewModels.Resources;
using Pivot.Framework.Domain.Shared;
using Radzen.Blazor;

namespace ParkingTracker.Shared.Tests.Features.Availability.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for the sharing switch of the Account tab and its first-time sheet: the switch is off by default, the sheet
///              opens on the first switch on and only its confirmation saves, the cancel leaves the switch off, a failed save shows a
///              message, the switch is hidden when the server does not offer sharing, and it is shown when sharing is already on.
/// </summary>
public sealed class AvailabilityShareTests : UiTestContext
{
	#region Switch Tests
	/// <summary>
	/// Verifies that the switch is off by default and shows its label.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_Default_ShouldShowTheSwitchOff()
	{
		var (_, cut) = await RenderOfferedAsync();

		cut.FindComponent<RadzenSwitch>().Instance.Value.Should().BeFalse();
		cut.Markup.Should().Contain(AvailabilityTexts.ShareLabel);
	}

	/// <summary>
	/// Verifies that the switch is not drawn when the server does not offer sharing and it is off.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_NotOffered_ShouldHideTheSwitch()
	{
		Config.Current.Returns(ClientConfigSnapshot.Default);
		var host = Render<AvailabilityShare>();
		await Resolve<AvailabilitySharingViewModel>().LoadAsync();

		host.FindAll("#availabilityShareToggle").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the switch is drawn, on, when sharing is already on although the server stopped offering it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_AlreadyOnAndNotOffered_ShouldShowTheSwitchOn()
	{
		Config.Current.Returns(ClientConfigSnapshot.Default);
		AvailabilityConsent.RefreshAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new AvailabilityConsentState(true, AvailabilityRules.NoticeVersion)));
		var host = Render<AvailabilityShare>();
		await host.WaitForAssertionAsync(() => host.FindComponent<RadzenSwitch>().Instance.Value.Should().BeTrue());
	}

	/// <summary>
	/// Verifies that the switch carries the accessible name of its label, and that the sheet texts are those of the resources.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_Switch_ShouldCarryItsAccessibleName()
	{
		var (host, cut) = await RenderOfferedAsync();

		cut.Find("#availabilityShareToggle").GetAttribute("aria-label").Should().Be(AvailabilityTexts.ShareLabel);
		await cut.Find("#availabilityShareToggle").ClickAsync();
		await host.WaitForAssertionAsync(() => host.FindAll("#availabilitySheet").Should().HaveCount(1));
		host.Find("#availabilitySheet").TextContent.Should().Contain(AvailabilityTexts.SheetSent).And.Contain(AvailabilityTexts.SheetSeen).And.Contain(AvailabilityTexts.SheetKept).And.Contain(AvailabilityTexts.SheetStop);
	}
	#endregion

	#region Sheet Tests
	/// <summary>
	/// Verifies that the first switch on opens the sheet and saves nothing, and that the confirmation saves it as on.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Switch_FirstTimeThenConfirm_ShouldSaveOnlyOnConfirm()
	{
		var (host, cut) = await RenderOfferedAsync();

		await cut.Find("#availabilityShareToggle").ClickAsync();
		await AvailabilityConsent.DidNotReceiveWithAnyArgs().SetAsync(default, default);
		await host.WaitForAssertionAsync(() => host.FindAll("#availabilityConfirm").Should().HaveCount(1));
		await host.Find("#availabilityConfirm").ClickAsync();

		await AvailabilityConsent.Received(1).SetAsync(true, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the cancel in the sheet leaves sharing off and saves nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Switch_FirstTimeThenCancel_ShouldLeaveItOff()
	{
		var (host, cut) = await RenderOfferedAsync();

		await cut.Find("#availabilityShareToggle").ClickAsync();
		await host.WaitForAssertionAsync(() => host.FindAll("#availabilityCancel").Should().HaveCount(1));
		await host.Find("#availabilityCancel").ClickAsync();

		await AvailabilityConsent.DidNotReceiveWithAnyArgs().SetAsync(default, default);
		Resolve<AvailabilitySharingViewModel>().IsOn.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a failed save after the confirmation keeps the sheet open, shows the message in it and leaves the switch off.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Confirm_SaveFails_ShouldKeepTheSheetOpenWithTheMessage()
	{
		AvailabilityConsent.SetAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Result.Failure(new Error("x", "y")));
		var (host, cut) = await RenderOfferedAsync();

		await cut.Find("#availabilityShareToggle").ClickAsync();
		await host.WaitForAssertionAsync(() => host.FindAll("#availabilityConfirm").Should().HaveCount(1));
		await host.Find("#availabilityConfirm").ClickAsync();

		host.Find("#availabilitySheetError").TextContent.Trim().Should().Be(AvailabilityTexts.SaveFailed);
		host.FindAll("#availabilityConfirm").Should().HaveCount(1);
		Resolve<AvailabilitySharingViewModel>().IsOn.Should().BeFalse();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Renders the component in a dialog host while the server offers sharing, and waits for the consent to load.
	/// </summary>
	/// <returns>The dialog host that holds the sheet once opened, and the component.</returns>
	private async Task<(IRenderedComponent<RadzenDialog> Host, IRenderedComponent<AvailabilityShare> Cut)> RenderOfferedAsync()
	{
		Config.Current.Returns(ClientConfigSnapshot.Default with { Availability = true });
		var host = Render<RadzenDialog>();
		var cut = Render<AvailabilityShare>();
		await cut.WaitForAssertionAsync(() => cut.FindAll("#availabilityShareToggle").Should().HaveCount(1)).ConfigureAwait(false);
		return (host, cut);
	}
	#endregion
}
