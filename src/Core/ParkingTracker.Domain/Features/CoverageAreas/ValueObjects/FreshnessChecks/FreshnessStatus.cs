using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The outcome of a freshness evaluation of one published dataset; only <see cref="Fresh"/> data may serve a decision.
/// </summary>
public enum FreshnessStatus
{
	/// <summary>
	/// Verified within its maximum age.
	/// </summary>
	Fresh = 1,

	/// <summary>
	/// Older than its maximum age, with no failure recorded since the last verification.
	/// </summary>
	Stale = 2,

	/// <summary>
	/// Older than its maximum age, and the last refresh after the verification failed.
	/// </summary>
	Failing = 3,

	/// <summary>
	/// Never published for the area.
	/// </summary>
	Missing = 4,
}
