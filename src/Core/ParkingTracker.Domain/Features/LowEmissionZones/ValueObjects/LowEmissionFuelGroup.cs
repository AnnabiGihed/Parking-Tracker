namespace ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The two fuel groups the Brussels low-emission zone treats differently. A hybrid follows the fuel of its engine;
///              an electric or hydrogen vehicle is in neither group.
/// </summary>
public enum LowEmissionFuelGroup
{
	/// <summary>
	/// Diesel.
	/// </summary>
	Diesel = 1,

	/// <summary>
	/// Petrol, LPG, CNG, LNG and bioethanol.
	/// </summary>
	Petrol = 2,
}
