using ParkingTracker.Domain.Features.Vehicles.ValueObjects.Charging;

namespace ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One car of the Open EV Data file, as the catalogue builder reads it: the identity, the make resolved through the
///              curated makes (the raw brand is kept), the usable battery, the plugs and power of AC and DC charging, and the consumption
///              and range when the file has them. The raw port names are kept beside the plugs that map to a
///              <see cref="ChargingConnector"/>, because a port such as <c>tesla_suc</c> has no connector value and is dropped.
/// </summary>
/// <param name="OevId">The identifier of the car in the Open EV Data file.</param>
/// <param name="Brand">The brand as the file writes it.</param>
/// <param name="MakeCode">The make code resolved from the brand, or <see langword="null"/> when the curated makes do not list it.</param>
/// <param name="Model">The model as the file writes it.</param>
/// <param name="Variant">The variant text; empty when the file has none.</param>
/// <param name="ReleaseYear">The year the car was released.</param>
/// <param name="UsableBatteryKwh">The usable battery in kWh.</param>
/// <param name="AcConnectors">The AC plugs: <c>type1</c> is <see cref="ChargingConnector.Type1"/>, <c>type2</c> is <see cref="ChargingConnector.Type2"/>.</param>
/// <param name="AcPorts">The AC ports as the file writes them.</param>
/// <param name="AcMaxKw">The maximum AC power in kW, or <see langword="null"/> when unknown.</param>
/// <param name="DcConnectors">The DC plugs: <c>ccs</c> and <c>tesla_ccs</c> are <see cref="ChargingConnector.Ccs"/>, <c>chademo</c> is <see cref="ChargingConnector.Chademo"/>.</param>
/// <param name="DcPorts">The DC ports as the file writes them, including <c>tesla_suc</c>.</param>
/// <param name="DcMaxKw">The maximum DC power in kW, or <see langword="null"/> when unknown.</param>
/// <param name="ConsumptionKwhPer100Km">The average consumption in kWh per 100 km, or <see langword="null"/> when unknown.</param>
/// <param name="RangeKm">The range in km, or <see langword="null"/> when the file has none (most cars).</param>
public sealed record EvSpecification(
	Guid OevId,
	string Brand,
	string? MakeCode,
	string Model,
	string Variant,
	int ReleaseYear,
	double UsableBatteryKwh,
	IReadOnlyList<ChargingConnector> AcConnectors,
	IReadOnlyList<string> AcPorts,
	double? AcMaxKw,
	IReadOnlyList<ChargingConnector> DcConnectors,
	IReadOnlyList<string> DcPorts,
	double? DcMaxKw,
	double? ConsumptionKwhPer100Km,
	int? RangeKm);
