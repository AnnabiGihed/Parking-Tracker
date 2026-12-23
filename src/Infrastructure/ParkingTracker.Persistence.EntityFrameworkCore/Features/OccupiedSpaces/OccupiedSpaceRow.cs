using NetTopologySuite.Geometries;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>occupied_spaces</c> (ADR-0054). It has no column that leads to an account, and none may be added.
/// </summary>
internal sealed class OccupiedSpaceRow
{
	#region Properties
	/// <summary>
	/// Gets the random identifier of the claim, the key of the row.
	/// </summary>
	public required Guid ClaimId { get; init; }

	/// <summary>
	/// Gets the published position of the space, in EPSG:3857.
	/// </summary>
	public required Point Position { get; init; }

	/// <summary>
	/// Gets or sets when the space stops being shown, in UTC and to the hour.
	/// </summary>
	public required DateTimeOffset ExpiresAtUtc { get; set; }
	#endregion
}
