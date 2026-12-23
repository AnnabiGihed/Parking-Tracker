using Bunit;
using NSubstitute;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Shared.Features.OccupiedSpaces.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Resources;
using Radzen.Blazor;

namespace ParkingTracker.Shared.Tests.Features.OccupiedSpaces.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for the switch that shows the exact parking space to other users and its sheet: hidden while the server does not
///              offer it, the sheet says everything that others can see, only its confirmation gives the consent, and a missing alert is told.
/// </summary>
public sealed class OccupiedSpaceShareTests : UiTestContext
{
	#region Tests
	/// <summary>
	/// Verifies that the switch is not drawn while the server does not offer the feature.
	/// </summary>
	[Fact]
	public void Render_NotOffered_ShouldHideTheSwitch()
	{
		var cut = Render<OccupiedSpaceShare>();

		cut.FindAll("#occupiedSpaceShareToggle").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the first switch on shows the whole sheet, and that only the confirmation gives the consent.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SwitchOnThenConfirm_ShouldShowTheSheetAndGiveTheConsent()
	{
		var (host, cut) = RenderOffered();
		cut.Find("#occupiedSpaceShareToggle").GetAttribute("aria-label").Should().Be(OccupiedSpaceTexts.ShareLabel);

		await cut.Find("#occupiedSpaceShareToggle").ClickAsync();
		await host.WaitForAssertionAsync(() => host.FindAll("#occupiedSpaceSheet").Should().HaveCount(1));
		host.Find("#occupiedSpaceSheet").TextContent.Should().Contain(OccupiedSpaceTexts.SheetSeen).And.Contain(OccupiedSpaceTexts.SheetRisk).And.Contain(OccupiedSpaceTexts.SheetKept).And.Contain(OccupiedSpaceTexts.SheetStop);
		await OccupiedSpaceConsent.DidNotReceiveWithAnyArgs().GiveAsync(default);

		await host.Find("#occupiedSpaceConfirm").ClickAsync();
		await OccupiedSpaceConsent.Received(1).GiveAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the driver is told to switch on the parking alerts when a departure would not be noticed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SwitchOn_AlertsOff_ShouldTellTheDriver()
	{
		var (host, cut) = RenderOffered();
		AlertCoordinator.ShouldRunAsync(Arg.Any<CancellationToken>()).Returns(false);

		await cut.Find("#occupiedSpaceShareToggle").ClickAsync();

		cut.Find("#occupiedSpaceShareError").TextContent.Trim().Should().Be(OccupiedSpaceTexts.NeedsAlerts);
		host.FindAll("#occupiedSpaceSheet").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a consent that could not be read is told, with a button that reads it again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_ConsentUnknown_ShouldSayItAndOfferToCheckAgain()
	{
		OccupiedSpaceConsent.IsOn.Returns((bool?)null);
		var (_, cut) = RenderOffered();
		cut.Find("#occupiedSpaceShareUnknown").TextContent.Trim().Should().Be(OccupiedSpaceTexts.StatusUnknown);

		OccupiedSpaceConsent.IsOn.Returns(true);
		await cut.Find("#occupiedSpaceCheckAgain").ClickAsync();

		cut.FindAll("#occupiedSpaceShareUnknown").Should().BeEmpty();
		await OccupiedSpaceConsent.Received(2).RefreshAsync(Arg.Any<CancellationToken>());
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Renders the switch in a dialog host while the server offers the feature and the parking alerts work.
	/// </summary>
	/// <returns>The dialog host and the component.</returns>
	private (IRenderedComponent<RadzenDialog> Host, IRenderedComponent<OccupiedSpaceShare> Cut) RenderOffered()
	{
		Config.Current.Returns(ClientConfigSnapshot.Default with { OccupiedSpaces = true });
		AlertCoordinator.ShouldRunAsync(Arg.Any<CancellationToken>()).Returns(true);
		Resolve<IActivityRecognitionPermissions>().IsGrantedAsync(Arg.Any<CancellationToken>()).Returns(true);
		return (Render<RadzenDialog>(), Render<OccupiedSpaceShare>());
	}
	#endregion
}
