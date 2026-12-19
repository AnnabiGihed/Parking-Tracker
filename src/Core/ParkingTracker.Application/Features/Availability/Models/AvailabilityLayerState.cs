namespace ParkingTracker.Application.Features.Availability.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tells the three apart that the map must not mix up (ADR-0045 section 6): no signal for the area, no spot freed recently, and
///              spots freed. "Could not load" is a failed result, not a state.
/// </summary>
public enum AvailabilityLayerState
{
	/// <summary>
	/// The server says the feature is off, so nothing is read and nothing is drawn.
	/// </summary>
	Off = 0,

	/// <summary>
	/// Availability is not published for this area, which never means that it is full.
	/// </summary>
	NotEnabled = 1,

	/// <summary>
	/// Availability is published for the area and no segment is listed as available.
	/// </summary>
	NoRecentSpot = 2,

	/// <summary>
	/// At least one segment of the area is listed as available.
	/// </summary>
	Showing = 3,
}
