using ParkingTracker.Contracts.Features.Profiles;

namespace ParkingTracker.Application.Features.AccountResources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port of the own vehicle on the server: <c>/api/v1/me/vehicle</c> (ADR-0042, ADR-0043).
/// </summary>
public interface IVehicleClient : IRevisionedResourceClient<ProfileVehicleSection>
{
}
