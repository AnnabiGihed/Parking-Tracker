namespace ParkingTracker.Backend.Application.Features.PublishedData.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A data query that reads the rows inside a bounding box, so one validator can check the box of every such query.
/// </summary>
public interface IBoundingBoxQuery
{
	#region Properties
	/// <summary>
	/// Gets the bounding box as <c>minLon,minLat,maxLon,maxLat</c> in EPSG:4326, or <see langword="null"/> when the caller sent none.
	/// </summary>
	string? BoundingBox { get; }
	#endregion
}
