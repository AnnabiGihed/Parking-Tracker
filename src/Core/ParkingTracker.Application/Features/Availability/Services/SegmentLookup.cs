using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Domain.Features.Availability.Services;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

namespace ParkingTracker.Application.Features.Availability.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="ISegmentLookup"/> over the zone surfaces of <c>GET /zones</c>, which carry the segment key of each surface.
/// </summary>
public sealed class SegmentLookup : ISegmentLookup
{
	#region Fields
	/// <summary>
	/// The port that reads the zone surfaces.
	/// </summary>
	private readonly IParkingBrusselsClient zones;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SegmentLookup"/> class.
	/// </summary>
	/// <param name="zones">The port that reads the zone surfaces.</param>
	public SegmentLookup(IParkingBrusselsClient zones)
	{
		ArgumentNullException.ThrowIfNull(zones);
		this.zones = zones;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Gets the box that a lookup reads for a place: the cell of a fixed grid that holds the place, grown by <see cref="AvailabilityRules.LookupMargin"/>.
	/// Two places in the same cell give the identical box, so the request cannot say where in the cell the car is, and the margin lets a place at
	/// the edge of its cell still find the surface it stands on.
	/// </summary>
	/// <param name="place">The place of the car.</param>
	/// <returns>The box to read, in degrees.</returns>
	public static GeoBox BoxFor(GeoPoint place)
	{
		var south = Math.Floor(place.Latitude / AvailabilityRules.LookupCellLatitude) * AvailabilityRules.LookupCellLatitude;
		var west = Math.Floor(place.Longitude / AvailabilityRules.LookupCellLongitude) * AvailabilityRules.LookupCellLongitude;
		var cell = new GeoBox(south, west, south + AvailabilityRules.LookupCellLatitude, west + AvailabilityRules.LookupCellLongitude);
		return cell.Pad(AvailabilityRules.LookupMargin);
	}
	#endregion

	#region ISegmentLookup Implementation
	/// <inheritdoc />
	public async Task<string?> FindAsync(GeoPoint place, double accuracyMetres, CancellationToken cancellationToken = default)
	{
		var read = await zones.GetZonesAsync(BoxFor(place), cancellationToken).ConfigureAwait(false);
		return read.IsSuccess ? SegmentLocator.Find(read.Value, place, accuracyMetres) : null;
	}
	#endregion
}
