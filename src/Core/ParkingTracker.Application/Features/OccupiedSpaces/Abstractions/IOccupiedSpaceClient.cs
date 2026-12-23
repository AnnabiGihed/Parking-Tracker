using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.OccupiedSpaces.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to <c>GET /api/v1/occupied-spaces?bbox=</c> (ADR-0054). A failed call is a failed <see cref="Result"/> with a
///              <c>ParkingApi.*</c> code, never an empty answer, because an empty map would look like free spaces.
/// </summary>
public interface IOccupiedSpaceClient
{
	#region Methods
	/// <summary>
	/// Reads the occupied spaces of a box.
	/// </summary>
	/// <param name="box">The area, in degrees.</param>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns>The positions of the occupied spaces, or the failure of the call.</returns>
	Task<Result<IReadOnlyList<GeoPoint>>> ReadAsync(GeoBox box, CancellationToken cancellationToken = default);
	#endregion
}
