namespace ParkingTracker.ShadowCompare.Features.Points;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The shape of <c>shadow-points.json</c>, the committed list of the places the comparison asks about.
/// </summary>
public sealed class ShadowPointFile
{
	#region Properties
	/// <summary>
	/// Gets or sets how and when the list was made.
	/// </summary>
	public string? Generated { get; set; }

	/// <summary>
	/// Gets or sets the points.
	/// </summary>
	public IList<ShadowPoint> Points { get; set; } = new List<ShadowPoint>();
	#endregion
}
