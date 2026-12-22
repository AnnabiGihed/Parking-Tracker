using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Contracts.Features.VehicleCatalogue;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;

namespace ParkingTracker.ApiService.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns the published car models into the transport records of the v1 contract. The list keeps its order (the most
///              registered first); the registrations are not sent.
/// </summary>
internal static class VehicleCatalogueMapper
{
	#region Public Methods
	/// <summary>
	/// Maps the answer of the car models query.
	/// </summary>
	/// <param name="answer">The answer: the models and, when they are published, one freshness entry.</param>
	/// <returns>The transport record.</returns>
	public static VehicleModelsResponse ToResponse(DataAnswer<VehicleModelEntry> answer)
	{
		ArgumentNullException.ThrowIfNull(answer);
		var verified = answer.Freshness.Count > 0 ? answer.Freshness[0].VerifiedAtUtc : null;
		return new VehicleModelsResponse(
			[.. answer.Rows.Select(model => new VehicleModelResponse(model.Name, model.FirstYear, model.LastYear))],
			verified is null ? null : new DateTimeOffset(DateTime.SpecifyKind(verified.Value, DateTimeKind.Utc)));
	}
	#endregion
}
