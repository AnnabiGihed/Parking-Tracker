namespace ParkingTracker.Backend.Application.Features.CityDocuments.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The rules of a delivery of the City documents by the admin's phone (ADR-0053), shared by the API, which receives it, and
///              the jobs host, which uses it.
/// </summary>
public static class CityDocumentDelivery
{
	#region Static Instances
	/// <summary>
	/// How long a received document stays usable.
	/// </summary>
	public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);
	#endregion
}
