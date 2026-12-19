using ParkingTracker.Application.Features.Availability.Models;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.Availability.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to <c>GET /api/v1/availability?bbox=</c>. The adapter keeps the last answer of each box in memory and asks again with
///              its entity tag, so a <c>304</c> or an answer still inside its lifetime costs no new data. A failed call is a failed
///              <see cref="Result"/> with a <c>ParkingApi.*</c> code, never an empty answer.
/// </summary>
public interface IAvailabilityReadClient
{
	#region Methods
	/// <summary>
	/// Reads which segments of a box are available.
	/// </summary>
	/// <param name="box">The area, in degrees.</param>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns>The answer, or the failure of the call.</returns>
	Task<Result<AvailabilityRead>> ReadAsync(GeoBox box, CancellationToken cancellationToken = default);
	#endregion
}
