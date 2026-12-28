namespace ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The steps of the European emission standard that the Brussels low-emission zone tells apart: Euro 6 has two, because
///              the later variants may stay longer.
/// </summary>
public enum LowEmissionStep
{
	/// <summary>
	/// Euro 1.
	/// </summary>
	Euro1 = 1,

	/// <summary>
	/// Euro 2.
	/// </summary>
	Euro2 = 2,

	/// <summary>
	/// Euro 3.
	/// </summary>
	Euro3 = 3,

	/// <summary>
	/// Euro 4.
	/// </summary>
	Euro4 = 4,

	/// <summary>
	/// Euro 5.
	/// </summary>
	Euro5 = 5,

	/// <summary>
	/// Euro 6 a, b, c and 6d-TEMP.
	/// </summary>
	Euro6 = 6,

	/// <summary>
	/// Euro 6d and 6e.
	/// </summary>
	Euro6d = 7,
}
