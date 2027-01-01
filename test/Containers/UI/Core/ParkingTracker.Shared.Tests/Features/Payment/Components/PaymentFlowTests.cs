using Bunit;
using NSubstitute;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects;
using ParkingTracker.Shared.Features.Car.Components;
using ParkingTracker.Shared.Features.Payment.Components;
using ParkingTracker.Shared.Features.SpotCheck.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.Payment;
using ParkingTracker.ViewModels.Features.SpotCheck;
using Radzen.Blazor;

namespace ParkingTracker.Shared.Tests.Features.Payment.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 01-2027
/// Purpose     : Component tests for <see cref="PayOptions"/> and <see cref="TimerOffer"/> with the real dialogs around them: the buttons of
///              the spot details open the payment application and copy the plate, and the return offers the timer sheet.
/// </summary>
public sealed class PaymentFlowTests : UiTestContext
{
	#region Test Infrastructure
	/// <summary>
	/// Renders the spot details, the timer offer and the timer sheet in one dialog host, and opens the details of a paid spot.
	/// </summary>
	/// <returns>The dialog host that holds the open sheet.</returns>
	private async Task<IRenderedComponent<RadzenDialog>> OpenPaidSpotAsync()
	{
		AnswerChecks(InZone(Verdict.Pay));
		AnswerSearches();
		var host = RenderInDialogHost<SpotDetailsSheet>();
		Render<TimerSheet>();
		Render<TimerOffer>();
		await host.InvokeAsync(() => Resolve<SpotCheckViewModel>().HandleMapClickAsync(Here)).ConfigureAwait(false);
		await host.InvokeAsync(() => Resolve<SpotDetailsViewModel>().Open()).ConfigureAwait(false);
		await host.WaitForAssertionAsync(() => host.FindAll("#detailsPayApps").Should().HaveCount(1)).ConfigureAwait(false);
		return host;
	}

	/// <summary>
	/// Opens Seety from a paid spot and comes back to the app.
	/// </summary>
	/// <returns>The dialog host that holds the offer of the timer.</returns>
	private async Task<IRenderedComponent<RadzenDialog>> PayAndReturnAsync()
	{
		Launcher.OpenAppAsync("com.sparks", Arg.Any<CancellationToken>()).Returns(true);
		var host = await OpenPaidSpotAsync().ConfigureAwait(false);
		await host.Find("[data-app=Seety]").ClickAsync().ConfigureAwait(false);
		await host.InvokeAsync(Resolve<TimerOfferViewModel>().HandleReturn).ConfigureAwait(false);
		await host.WaitForAssertionAsync(() => host.FindAll("#timerOffer").Should().HaveCount(1)).ConfigureAwait(false);
		return host;
	}
	#endregion

	#region Plate Tests
	/// <summary>
	/// Verifies that a saved plate has a button that shows it and copies it with one tap.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CopyPlate_PlateSaved_ShouldCopyItWithOneTap()
	{
		Vehicles.GetAsync(Arg.Any<CancellationToken>()).Returns(new VehicleDetails("tesla", null, 2022, FuelType.Electric, EuroNorm.Unknown, null, "1ABC234"));
		var host = await OpenPaidSpotAsync();
		await host.WaitForAssertionAsync(() => host.Find("#copyPlate").TextContent.Should().Be("Copy plate 1ABC234"));

		await host.Find("#copyPlate").ClickAsync();

		await Clipboard.Received(1).CopyAsync("1ABC234", Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the copy button is left out when no plate is saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CopyPlate_NoPlateSaved_ShouldNotBeShown()
	{
		var host = await OpenPaidSpotAsync();

		host.FindAll("#copyPlate").Should().BeEmpty();
	}
	#endregion

	#region Timer Offer Tests
	/// <summary>
	/// Verifies that accepting the offer replaces it with the timer sheet, without starting a timer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task TimerOffer_Accepted_ShouldShowTheTimerSheetOnly()
	{
		var host = await PayAndReturnAsync();
		host.FindAll("#spotDetails").Should().BeEmpty();

		await host.Find("#timerOfferAccept").ClickAsync();

		await host.WaitForAssertionAsync(() => host.FindAll("#timerForm").Should().HaveCount(1));
		host.FindAll("#timerOffer").Should().BeEmpty();
		Resolve<CarViewModel>().Timer.Should().BeNull();
	}

	/// <summary>
	/// Verifies that refusing the offer closes it and opens nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task TimerOffer_Refused_ShouldCloseAndStartNothing()
	{
		var host = await PayAndReturnAsync();

		await host.Find("#timerOfferRefuse").ClickAsync();

		await host.WaitForAssertionAsync(() => host.FindAll("#timerOffer, #timerForm").Should().BeEmpty());
		Resolve<CarViewModel>().Timer.Should().BeNull();
	}
	#endregion
}
