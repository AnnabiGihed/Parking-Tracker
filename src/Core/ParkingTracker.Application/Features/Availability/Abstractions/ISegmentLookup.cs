using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

namespace ParkingTracker.Application.Features.Availability.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Finds the street segment of a place from the zone surfaces the phone reads anyway, so that the server never learns a position
///              for it.
/// </summary>
public interface ISegmentLookup
{
	#region Methods
	/// <summary>
	/// Finds the segment of a place.
	/// </summary>
	/// <param name="place">The place.</param>
	/// <param name="accuracyMetres">The accuracy of the place in metres.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the segment key, or <see langword="null"/> when the place is on no segment or the zones cannot be read.</returns>
	Task<string?> FindAsync(GeoPoint place, double accuracyMetres, CancellationToken cancellationToken = default);
	#endregion
}
