namespace ParkingTracker.Backend.Application.Features.PublishedData.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The most rows one box query returns, per source, mirroring the <c>count</c> the phone puts on the same upstream
///              requests: 3000 street surfaces and 5000 of every other layer. A box with more rows is refused with
///              <c>box-too-large</c> so the phone sends a smaller one, instead of being given truncated data.
/// </summary>
public static class RowCaps
{
	#region Constants
	/// <summary>
	/// The most street surfaces one box query returns.
	/// </summary>
	public const int Zones = 3000;

	/// <summary>
	/// The most rows of any other layer one box query returns: spaces, mailles, address points, works, car parks and charging points.
	/// </summary>
	public const int Layer = 5000;
	#endregion
}
