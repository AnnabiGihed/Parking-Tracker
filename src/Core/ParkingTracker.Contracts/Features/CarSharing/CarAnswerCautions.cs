namespace ParkingTracker.Contracts.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The cautions of <see cref="CarAnswerResponse"/>.
/// </summary>
public static class CarAnswerCautions
{
	#region Constants
	/// <summary>
	/// Roadworks or an event are at the place.
	/// </summary>
	public const string Roadworks = "Roadworks"; // not-user-text: contract value

	/// <summary>
	/// The roadworks could not be checked.
	/// </summary>
	public const string RoadworksUnknown = "RoadworksUnknown"; // not-user-text: contract value

	/// <summary>
	/// A reserved space is close by.
	/// </summary>
	public const string ReservedSpaceNearby = "ReservedSpaceNearby"; // not-user-text: contract value
	#endregion
}
