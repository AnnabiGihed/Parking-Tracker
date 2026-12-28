using Bunit;
using Microsoft.AspNetCore.Components;
using NSubstitute;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Domain.Features.Vehicles.Errors;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects.Charging;
using ParkingTracker.Shared.Features.Vehicles.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Vehicles;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Shared.Tests.Features.Vehicles.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for the My vehicle form: every field the plan names, the plugs, battery and range only for an electric
///              vehicle or a plug-in hybrid, the plate in capitals, a save through the store with a toast that closes the form, the
///              rule of the domain that the values break, and "Remove" only for a saved vehicle.
/// </summary>
public sealed class VehicleFormTests : UiTestContext
{
	#region Test Infrastructure
	/// <summary>
	/// A saved electric car.
	/// </summary>
	private static readonly VehicleDetails Electric = new("tesla", "Model 3", 2022, FuelType.Electric, EuroNorm.Unknown, new ChargingDetails([ChargingConnector.Type2], 57.5, 450), "1ABC234");

	/// <summary>
	/// Renders the form and opens the view model.
	/// </summary>
	/// <param name="saved">The vehicle the store holds, or <see langword="null"/> for none.</param>
	/// <returns>The rendered form.</returns>
	private async Task<IRenderedComponent<VehicleForm>> OpenAsync(VehicleDetails? saved = null)
	{
		Vehicles.GetAsync(Arg.Any<CancellationToken>()).Returns(saved);
		var host = Render<VehicleForm>();
		await Resolve<VehicleViewModel>().LoadAsync().ConfigureAwait(false);

		await host.InvokeAsync(Resolve<VehicleViewModel>().Open).ConfigureAwait(false);

		await host.WaitForAssertionAsync(() => host.FindAll("#vehicleForm").Should().HaveCount(1)).ConfigureAwait(false);
		return host;
	}
	#endregion

	#region Low-Emission Zone Tests
	/// <summary>
	/// Verifies that the form says it cannot tell without rules, follows the fuel, and opens the official website in the language of
	/// the screen.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task LowEmissionZone_Line_ShouldFollowTheFuelAndLinkToTheOfficialSite()
	{
		var host = await OpenAsync();

		host.Find("#vehicleLezState").TextContent.Should().StartWith("Cannot tell");
		host.FindAll("#vehicleLezDate").Should().BeEmpty();
		await host.InvokeAsync(() => Resolve<VehicleViewModel>().SelectFuel(FuelType.Electric));
		await host.WaitForAssertionAsync(() => host.Find("#vehicleLezState").TextContent.Should().Be("Your vehicle may drive in the zone."));
		await host.Find("#vehicleLezLink").ClickAsync();

		await Launcher.Received(1).OpenAsync(new Uri("https://www.lez.brussels/lez/en"), Arg.Any<CancellationToken>());
	}
	#endregion

	#region Field Tests
	/// <summary>
	/// Verifies that a new vehicle shows the fields that every vehicle has, with their labels, and no charging fields or "Remove".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Fields_NewPetrolVehicle_ShouldShowTheCommonFieldsOnly()
	{
		var host = await OpenAsync();

		foreach (var id in new[] { "#vehicleMake", "#vehicleModel", "#vehicleYear", "#vehicleFuel", "#vehicleEuro", "#vehiclePlate", "#vehicleSave" })
		{
			host.FindAll(id).Should().HaveCount(1, id);
		}

		host.FindAll("#vehicleConnectors, #vehicleBattery, #vehicleRange, #vehicleRemove").Should().BeEmpty();
		host.FindAll("label").Select(label => label.TextContent).Should().Equal("Make", "Model", "Year", "Fuel", "Emission standard", "Plate");
		host.Find("#vehiclePlate").GetAttribute("autocapitalize").Should().Be("characters");
		host.Find("#vehiclePlate").ClassList.Should().Contain("plate-input");
	}

	/// <summary>
	/// Verifies that an electric vehicle shows the plugs, battery and range, and that another fuel hides them again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Fields_FuelChanged_ShouldShowChargingFieldsOnlyForPlugIns()
	{
		var host = await OpenAsync();

		host.FindAll("#vehicleEuro").Should().HaveCount(1);
		await host.InvokeAsync(() => Resolve<VehicleViewModel>().SelectFuel(FuelType.Electric));

		await host.WaitForAssertionAsync(() =>
		{
			host.FindAll("#vehicleEuro").Should().BeEmpty();
			host.FindAll("#vehicleConnectors").Should().HaveCount(1);
			host.FindAll("#vehicleBattery").Should().HaveCount(1);
			host.FindAll("#vehicleRange").Should().HaveCount(1);
		});
		host.FindAll("#vehicleConnectors .rz-chkbox-label, #vehicleConnectors label").Select(label => label.TextContent.Trim()).Should().Contain(["Type 2", "CCS", "CHAdeMO", "Type 1"]);

		await host.InvokeAsync(() => Resolve<VehicleViewModel>().SelectFuel(FuelType.Diesel));

		await host.WaitForAssertionAsync(() => host.FindAll("#vehicleConnectors, #vehicleBattery, #vehicleRange").Should().BeEmpty());
		host.FindAll("#vehicleEuro").Should().HaveCount(1);
	}

	/// <summary>
	/// Verifies that a saved vehicle fills the fields and offers "Remove".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Fields_VehicleSaved_ShouldBeFilledAndOfferRemove()
	{
		var host = await OpenAsync(Electric);

		host.Find("input#vehicleModel").GetAttribute("value").Should().Be("Model 3");
		host.Find("#vehiclePlate").GetAttribute("value").Should().Be("1ABC234");
		host.FindAll("#vehicleConnectors").Should().HaveCount(1);
		host.FindAll("#vehicleRemove").Should().HaveCount(1);
	}

	/// <summary>
	/// Verifies that the plate is written in capitals as it is typed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Plate_Typed_ShouldBeUpperCase()
	{
		var host = await OpenAsync();

		await host.Find("#vehiclePlate").InputAsync("1abc234");

		Resolve<VehicleViewModel>().Plate.Should().Be("1ABC234");
	}
	#endregion

	#region Model Tests
	/// <summary>
	/// Verifies that the model is typed in an auto-complete that keeps free text: what is typed reaches the view model, and no source
	/// credit is shown while no model is suggested.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Model_TypedWithoutSuggestions_ShouldKeepTheTextAndShowNoCredit()
	{
		var host = await OpenAsync();

		await host.Find("input#vehicleModel").ChangeAsync(new ChangeEventArgs { Value = "Zoe Intens" });

		Resolve<VehicleViewModel>().Model.Should().Be("Zoe Intens");
		host.FindAll("#vehicleModelSource").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the models of the chosen make are suggested and credited to the RDW register under the field, and that the
	/// credit goes away when the make has no models.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Model_MakeWithModels_ShouldCreditTheRegister()
	{
		VehicleModels.GetModelsAsync("tesla", Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<VehicleModelOption>>([new VehicleModelOption("MODEL Y", 2020, 2026)]));
		var host = await OpenAsync();

		await host.InvokeAsync(() => Resolve<VehicleViewModel>().SelectMakeAsync("tesla"));

		await host.WaitForAssertionAsync(() => host.Find("#vehicleModelSource").TextContent.Should().Contain("Team Open Data RDW"));
		Resolve<VehicleViewModel>().ModelSuggestions.Should().Equal("MODEL Y");

		await host.InvokeAsync(() => Resolve<VehicleViewModel>().SelectMakeAsync("other"));

		await host.WaitForAssertionAsync(() => host.FindAll("#vehicleModelSource").Should().BeEmpty());
	}

	/// <summary>
	/// Verifies that a model typed after the models were suggested is saved as typed, the way a model that is not listed is.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Submit_ModelNotInTheSuggestions_ShouldSaveTheTypedText()
	{
		VehicleModels.GetModelsAsync("tesla", Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<VehicleModelOption>>([new VehicleModelOption("MODEL Y", 2020, 2026)]));
		var host = await OpenAsync();
		var vehicle = Resolve<VehicleViewModel>();
		await host.InvokeAsync(() => vehicle.SelectMakeAsync("tesla"));
		vehicle.Year = 2024;

		await host.Find("input#vehicleModel").ChangeAsync(new ChangeEventArgs { Value = "Plaid Special" });
		await host.Find("#vehicleSave").ClickAsync();

		await Vehicles.Received(1).SaveAsync(Arg.Is<VehicleDetails>(details => details.Make == "tesla" && details.Model == "Plaid Special"), Arg.Any<CancellationToken>());
	}
	#endregion

	#region Save Tests
	/// <summary>
	/// Verifies that a submit saves through the store, shows the toast and closes the form.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Submit_ValidValues_ShouldSaveToastAndClose()
	{
		var host = await OpenAsync();
		var vehicle = Resolve<VehicleViewModel>();
		vehicle.Make = "renault";
		vehicle.Year = 2019;

		await host.Find("#vehicleSave").ClickAsync();

		await Vehicles.Received(1).SaveAsync(Arg.Is<VehicleDetails>(details => details.Make == "renault" && details.Year == 2019), Arg.Any<CancellationToken>());
		Resolve<ToastViewModel>().Message.Should().Be("Vehicle saved.");
		Resolve<VehicleViewModel>().IsOpen.Should().BeFalse();
		vehicle.IsOpen.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the rule of the domain that the values break is shown in the form and the form stays open.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Submit_DomainRefuses_ShouldShowTheMessage()
	{
		Vehicles.SaveAsync(Arg.Any<VehicleDetails>(), Arg.Any<CancellationToken>()).Returns(Result.Failure(VehicleErrors.MakeUnknown));
		var host = await OpenAsync();
		Resolve<VehicleViewModel>().Year = 2019;

		await host.Find("#vehicleSave").ClickAsync();

		await host.WaitForAssertionAsync(() => host.Find("#vehicleError").TextContent.Should().Be(VehicleErrors.MakeUnknown.Message));
		host.FindAll("#vehicleForm").Should().HaveCount(1);
	}

	/// <summary>
	/// Verifies that an empty year shows "Enter the model year." in the form and saves nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Submit_EmptyYear_ShouldAskForTheYear()
	{
		var host = await OpenAsync();

		await host.Find("#vehicleSave").ClickAsync();

		await host.WaitForAssertionAsync(() => host.Find("#vehicleError").TextContent.Should().Be("Enter the model year."));
		await Vehicles.DidNotReceive().SaveAsync(Arg.Any<VehicleDetails>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that "Remove" removes the saved vehicle, shows the toast and closes the form.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Remove_Tap_ShouldRemoveToastAndClose()
	{
		var host = await OpenAsync(Electric);

		await host.Find("#vehicleRemove").ClickAsync();

		await Vehicles.Received(1).RemoveAsync(Arg.Any<CancellationToken>());
		Resolve<ToastViewModel>().Message.Should().Be("Vehicle removed.");
		Resolve<VehicleViewModel>().IsOpen.Should().BeFalse();
	}
	#endregion
}
