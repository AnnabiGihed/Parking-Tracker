namespace ParkingTracker.Domain.Features.Availability.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The two moments a driver may share for a street segment (ADR-0045 section 2): the car parked there, or it left. The names
///              are the values of the <c>kind</c> field of the API; a new kind is appended, never inserted.
/// </summary>
public enum ContributionKind
{
	/// <summary>
	/// A car parked on the segment.
	/// </summary>
	Parked = 0,

	/// <summary>
	/// A car left the segment.
	/// </summary>
	Left = 1,
}
