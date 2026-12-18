using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects.Charging;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects.Makes;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.ViewModels.Features.Vehicles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The lists of choices of the My vehicle dialog with the readable text of each: the makes of the reference data, the fuels, the
///              emission standards and the plugs. The texts live here and not in the domain, because the domain stores codes and numbers
///              that are never renamed, while the texts are what the user reads.
/// </summary>
public static class VehicleOptions
{
	#region Properties
	/// <summary>
	/// Gets the fuels with their readable names in the language of the screen.
	/// </summary>
	public static IReadOnlyList<VehicleOption<FuelType>> Fuels => Array.AsReadOnly(
	[
		new VehicleOption<FuelType>(FuelType.Petrol, VehicleTexts.FuelPetrol),
		new VehicleOption<FuelType>(FuelType.Diesel, VehicleTexts.FuelDiesel),
		new VehicleOption<FuelType>(FuelType.Hybrid, VehicleTexts.FuelHybrid),
		new VehicleOption<FuelType>(FuelType.PlugInHybrid, VehicleTexts.FuelPlugInHybrid),
		new VehicleOption<FuelType>(FuelType.Electric, VehicleTexts.FuelElectric),
		new VehicleOption<FuelType>(FuelType.Gas, VehicleTexts.FuelGas),
	]);

	/// <summary>
	/// Gets the emission standards, Euro 1 to Euro 6 and then "Unknown" in the language of the screen.
	/// </summary>
	public static IReadOnlyList<VehicleOption<EuroNorm>> EuroNorms => Array.AsReadOnly(
	[
		new VehicleOption<EuroNorm>(EuroNorm.Euro1, "Euro 1"), // not-user-text: the name of an emission standard, the same in every language
		new VehicleOption<EuroNorm>(EuroNorm.Euro2, "Euro 2"), // not-user-text: the name of an emission standard, the same in every language
		new VehicleOption<EuroNorm>(EuroNorm.Euro3, "Euro 3"), // not-user-text: the name of an emission standard, the same in every language
		new VehicleOption<EuroNorm>(EuroNorm.Euro4, "Euro 4"), // not-user-text: the name of an emission standard, the same in every language
		new VehicleOption<EuroNorm>(EuroNorm.Euro5, "Euro 5"), // not-user-text: the name of an emission standard, the same in every language
		new VehicleOption<EuroNorm>(EuroNorm.Euro6, "Euro 6"), // not-user-text: the name of an emission standard, the same in every language
		new VehicleOption<EuroNorm>(EuroNorm.Unknown, VehicleTexts.EuroUnknown),
	]);

	/// <summary>
	/// Gets the plugs with their readable names; they are standard names and the same in every language.
	/// </summary>
	public static IReadOnlyList<VehicleOption<ChargingConnector>> Connectors => Array.AsReadOnly(
	[
		new VehicleOption<ChargingConnector>(ChargingConnector.Type2, "Type 2"), // not-user-text: the name of a plug standard, the same in every language
		new VehicleOption<ChargingConnector>(ChargingConnector.Ccs, "CCS"),
		new VehicleOption<ChargingConnector>(ChargingConnector.Chademo, "CHAdeMO"),
		new VehicleOption<ChargingConnector>(ChargingConnector.Type1, "Type 1"), // not-user-text: the name of a plug standard, the same in every language
	]);
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds the makes the screen lists: the published makes with their names as published, then "Other" last in the language of the
	/// screen. It is built on each call, so a change of language shows at the next screen.
	/// </summary>
	/// <param name="published">The vehicle makes of the reference data, in the order the server published them.</param>
	/// <returns>The options; only "Other" when nothing is published.</returns>
	public static IReadOnlyList<VehicleOption<string>> MakesOf(IReadOnlyList<VehicleMakeEntry> published)
	{
		ArgumentNullException.ThrowIfNull(published);
		return Array.AsReadOnly(
		[
			.. published.Where(make => !string.Equals(make.Code, VehicleMakes.Other, StringComparison.Ordinal)).Select(make => new VehicleOption<string>(make.Code, make.Name)),
			new VehicleOption<string>(VehicleMakes.Other, VehicleTexts.MakeOther),
		]);
	}
	#endregion
}
