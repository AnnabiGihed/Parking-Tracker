using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Contracts.Features.Profiles;

namespace ParkingTracker.Infrastructure.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The own vehicle of the account over <c>/api/v1/me/vehicle</c> (ADR-0042, ADR-0043).
/// </summary>
internal sealed class VehicleClient : AccountResourceClient<ProfileVehicleSection>, IVehicleClient
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="VehicleClient"/> class.
	/// </summary>
	/// <param name="http">The client of the API.</param>
	public VehicleClient(HttpClient http)
		: base(http, "api/v1/me/vehicle", AccountResourceJsonContext.Default.ProfileVehicleSection)
	{
	}
	#endregion
}
