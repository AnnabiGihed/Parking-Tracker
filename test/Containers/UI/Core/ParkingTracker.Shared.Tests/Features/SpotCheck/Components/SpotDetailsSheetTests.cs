using Bunit;
using NSubstitute;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Shared.Features.SpotCheck.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Shell;
using ParkingTracker.ViewModels.Features.SpotCheck;

namespace ParkingTracker.Shared.Tests.Features.SpotCheck.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for <see cref="SpotDetailsSheet"/> (ui-design.md screen 9): it opens as a bottom sheet from the banner, shows
///              Why (the rule and the tariff for others, with the payment applications), Watch out (the notes as check chips), how the
///              answer was checked, and "I parked here", which saves the car, closes the sheet and shows the Car tab.
/// </summary>
public sealed class SpotDetailsSheetTests : UiTestContext
{
	#region Test Infrastructure
	/// <summary>
	/// Renders the sheet, gives the spot check an answer and opens the details.
	/// </summary>
	/// <param name="decision">The answer to show.</param>
	/// <returns>The dialog host that holds the open sheet.</returns>
	private async Task<IRenderedComponent<Radzen.Blazor.RadzenDialog>> OpenAsync(SpotDecision decision)
	{
		AnswerChecks(decision);
		AnswerSearches();
		var host = RenderInDialogHost<SpotDetailsSheet>();
		await host.InvokeAsync(() => Resolve<SpotCheckViewModel>().HandleMapClickAsync(Here)).ConfigureAwait(false);
		await host.InvokeAsync(() => Resolve<SpotDetailsViewModel>().Open()).ConfigureAwait(false);
		await host.WaitForAssertionAsync(() => host.FindAll(".rz-dialog.app-sheet #spotDetails").Should().HaveCount(1)).ConfigureAwait(false);
		return host;
	}
	#endregion

	#region Content Tests
	/// <summary>
	/// Verifies that a paid answer shows the reason, the tariff, the notes as check chips and the payment applications, and no "I parked here".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Open_PaidAnswer_ShouldShowWhyTheTariffTheNotesAndThePayApps()
	{
		var host = await OpenAsync(InZone(Verdict.Pay) with { TariffRule = new ParkingRule(ZoneType.Payable, null, new HashSet<DayOfWeek> { DayOfWeek.Monday }, null, null, false, 3m, null, null, null), Notes = [DecisionReason.Of(ReasonCode.PaidParking)] });

		host.Find("#detailsWhy").TextContent.Should().Be("The street list of your sector is not available.");
		host.Find("#detailsTariff").TextContent.Should().Contain("€3,00/h · Mon");
		host.Find("#detailsNotes .chip.tone-check").TextContent.Should().Be("paid parking");
		host.FindAll("#detailsPayApps button").Select(button => button.TextContent).Should().Equal("4411", "EasyPark", "Seety");
		host.FindAll("#detailsParkedHere").Should().BeEmpty();
		host.Find("#liveLine").Should().NotBeNull();
	}

	/// <summary>
	/// Verifies that a pay application opens through the launcher.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PayApp_Tap_ShouldOpenItThroughTheLauncher()
	{
		var host = await OpenAsync(InZone(Verdict.Pay));

		await host.FindAll("#detailsPayApps button")[1].ClickAsync();

		await Launcher.Received(1).OpenAsync(new Uri("https://www.easypark.com"), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an answer without notes has no "Watch out" section.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Open_WithoutNotes_ShouldLeaveOutWatchOut()
	{
		var host = await OpenAsync(InZone(Verdict.Free));

		host.FindAll("#detailsNotes, #detailsWatchHeading, #detailsTariff").Should().BeEmpty();
	}
	#endregion

	#region Parked Here Tests
	/// <summary>
	/// Verifies that "I parked here" saves the car, closes the sheet and shows the Car tab.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ParkedHere_Tap_ShouldSaveTheCarCloseTheSheetAndShowTheCarTab()
	{
		var host = await OpenAsync(InZone(Verdict.Free));

		await host.Find("#detailsParkedHere").ClickAsync();

		_ = Settings.Received(1).SaveCarAsync(Arg.Any<ParkingTracker.Domain.Features.Cars.ValueObjects.ParkedCar>());
		Resolve<ShellViewModel>().Current.Should().Be(AppTab.Car);
		await host.WaitForAssertionAsync(() => host.FindAll("#spotDetails").Should().BeEmpty());
	}

	/// <summary>
	/// Verifies that "I parked here" shows the Here tab with the choice of the parking space when spaces are near the car.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ParkedHere_SpacesNear_ShouldOfferTheSpaceOnTheHereTab()
	{
		var host = await OpenAsync(InZone(Verdict.Free));
		Settings.GetCarAsync().Returns(new ParkedCar(Here, Start, "Free here", string.Empty));
		AnswerSpaces(Here);
		Resolve<ShellViewModel>().Select(AppTab.Car);

		await host.Find("#detailsParkedHere").ClickAsync();

		await host.WaitForAssertionAsync(() => Resolve<ShellViewModel>().Current.Should().Be(AppTab.Here));
		Resolve<SpaceChoiceViewModel>().IsActive.Should().BeTrue();
	}
	#endregion
}
