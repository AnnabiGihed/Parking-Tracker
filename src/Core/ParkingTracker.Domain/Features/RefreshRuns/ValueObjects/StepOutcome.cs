namespace ParkingTracker.Domain.Features.RefreshRuns.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What happened to one source during a refresh run. The numbers are stable.
/// </summary>
public enum StepOutcome
{
	/// <summary>
	/// A new snapshot became the published dataset.
	/// </summary>
	Published = 1,

	/// <summary>
	/// The content was the same; only the verification moment moved forward.
	/// </summary>
	Unchanged = 2,

	/// <summary>
	/// The snapshot had invalid rows or the publication guard refused it.
	/// </summary>
	Rejected = 3,

	/// <summary>
	/// The source could not be fetched or parsed.
	/// </summary>
	Failed = 4,
}
