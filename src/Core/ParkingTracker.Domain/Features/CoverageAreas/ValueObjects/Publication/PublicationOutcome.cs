using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;

namespace ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What a coverage area did with a dataset it accepted, so the caller can record the step of the run and the status of
///              the snapshot. A rejection is a failure of the publication, not an outcome.
/// </summary>
public enum PublicationOutcome
{
	/// <summary>
	/// The snapshot became the published dataset of its source.
	/// </summary>
	Published = 1,

	/// <summary>
	/// The content was the same as the published one; only its verification moment moved forward.
	/// </summary>
	VerifiedUnchanged = 2,
}
