using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;

namespace ParkingTracker.Application.Features.Vehicles.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port that gives the My vehicle form the car models of a make that the API publishes from the Dutch vehicle register (ADR-0048).
///              The models only suggest what the user may type, so the port never fails: when the API cannot be reached the list is empty.
/// </summary>
public interface IVehicleModels
{
	#region Methods
	/// <summary>
	/// Returns the models of a make, the most registered first, held in memory so that choosing the same make again asks nothing.
	/// </summary>
	/// <param name="makeCode">The code of the make from the reference data; <c>other</c> and an empty code have no models.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the models; empty for a make without models, for <c>other</c> and when the API cannot be reached.</returns>
	Task<IReadOnlyList<VehicleModelOption>> GetModelsAsync(string makeCode, CancellationToken cancellationToken = default);
	#endregion
}
