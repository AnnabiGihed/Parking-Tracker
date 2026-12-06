using Bunit;
using NSubstitute;
using ParkingTracker.Domain.Features.Appearance.ValueObjects;
using ParkingTracker.Shared.Features.Appearance.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Appearance;

namespace ParkingTracker.Shared.Tests.Features.Appearance.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for the appearance sheet: three radio choices (follow the phone, light, dark) with the current one checked,
///              a choice that saves the mode and closes the sheet, and the opening and closing through the bridge.
/// </summary>
public sealed class AppearanceSheetTests : UiTestContext
{
	#region Sheet Tests
	/// <summary>
	/// Verifies that the sheet offers the three choices and checks the current one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Open_Default_ShouldOfferThreeChoicesWithTheCurrentChecked()
	{
		var host = RenderInDialogHost<AppearanceSheet>();

		await host.InvokeAsync(() => Resolve<AppearanceViewModel>().Open());

		await host.WaitForAssertionAsync(() => host.FindAll("#appearanceChoices [role=radio]").Should().HaveCount(3));
		host.Find(".rz-dialog-title").TextContent.Should().Be("Appearance");
		host.FindAll("[role=radio][aria-checked=true]").Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that choosing dark saves it, checks it and closes the sheet.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Choose_Dark_ShouldSaveTheModeAndCloseTheSheet()
	{
		var host = RenderInDialogHost<AppearanceSheet>();
		await host.InvokeAsync(() => Resolve<AppearanceViewModel>().Open());
		await host.WaitForAssertionAsync(() => host.FindAll("#appearanceChoices").Should().ContainSingle());

		await host.Find("[data-mode=Dark]").ClickAsync();

		Resolve<AppearanceViewModel>().Mode.Should().Be(AppearanceMode.Dark);
		await host.WaitForAssertionAsync(() => host.FindAll("#appearanceChoices").Should().BeEmpty());
		Resolve<AppearanceViewModel>().IsOpen.Should().BeFalse();
	}
	#endregion
}
