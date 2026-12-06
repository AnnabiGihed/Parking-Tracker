using Bunit;
using NSubstitute;
using ParkingTracker.Domain.Features.Navigation.ValueObjects;
using ParkingTracker.Shared.Features.Navigation.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Navigation;

namespace ParkingTracker.Shared.Tests.Features.Navigation.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for the navigation app sheet: two radio choices (Waze, Google Maps) with the current one checked, and a
///              choice that saves the application and closes the sheet.
/// </summary>
public sealed class NavigationAppSheetTests : UiTestContext
{
	#region Sheet Tests
	/// <summary>
	/// Verifies that the sheet offers the two choices and checks Waze by default.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Open_Default_ShouldOfferTwoChoicesWithWazeChecked()
	{
		var host = RenderInDialogHost<NavigationAppSheet>();

		await host.InvokeAsync(() => Resolve<NavigationAppViewModel>().Open());

		await host.WaitForAssertionAsync(() => host.FindAll("#navigationChoices [role=radio]").Should().HaveCount(2));
		host.Find(".rz-dialog-title").TextContent.Should().Be("Navigation app");
		host.Find("[role=radio][aria-checked=true]").TextContent.Should().Be("Waze");
	}

	/// <summary>
	/// Verifies that choosing Google Maps saves it, checks it and closes the sheet.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Choose_GoogleMaps_ShouldSaveTheChoiceAndCloseTheSheet()
	{
		var host = RenderInDialogHost<NavigationAppSheet>();
		await host.InvokeAsync(() => Resolve<NavigationAppViewModel>().Open());
		await host.WaitForAssertionAsync(() => host.FindAll("#navigationChoices").Should().ContainSingle());

		await host.Find("[data-app=GoogleMaps]").ClickAsync();

		await Settings.Received(1).SaveNavigationAppAsync(NavigationApp.GoogleMaps);
		Resolve<NavigationAppViewModel>().Choice.Should().Be(NavigationApp.GoogleMaps);
		await host.WaitForAssertionAsync(() => host.FindAll("#navigationChoices").Should().BeEmpty());
		Resolve<NavigationAppViewModel>().IsOpen.Should().BeFalse();
	}
	#endregion
}
