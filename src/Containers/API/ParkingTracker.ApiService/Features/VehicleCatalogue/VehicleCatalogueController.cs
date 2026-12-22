using Microsoft.AspNetCore.Mvc;
using ParkingTracker.ApiService.Features.ParkingData;
using ParkingTracker.Backend.Application.Features.VehicleCatalogue.Queries.GetVehicleModels;
using ParkingTracker.Contracts.Features.VehicleCatalogue;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ApiService.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Serves the car models of a make to the phone (ADR-0048), as the monthly job last read them from the RDW register. It
///              shares the route prefix, the sign-in and the <c>data</c> rate limit of the other data endpoints. The models change
///              once a month at most, so the answer may be reused for an hour (<c>private, max-age=3600</c>) and is revalidated with its
///              entity tag after that.
/// </summary>
[Tags("Vehicle catalogue")]
public sealed class VehicleCatalogueController : ParkingDataController
{
	#region Constants
	/// <summary>
	/// The cache header of the models: the phone may reuse the list for an hour.
	/// </summary>
	private const string ModelsCacheControl = "private, max-age=3600";
	#endregion

	#region Properties
	/// <inheritdoc />
	protected override string CacheControl => ModelsCacheControl;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="VehicleCatalogueController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries to their handlers.</param>
	public VehicleCatalogueController(ISender sender)
		: base(sender)
	{
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Reads the car models of a make.
	/// </summary>
	/// <param name="makeCode">The stable code of the make, as listed in the reference data.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the models, 304 for a matching If-None-Match, 400 for a code that is not well formed, 401 or 429.</returns>
	[HttpGet("vehicle-catalogue/makes/{makeCode}/models")]
	[EndpointName("getVehicleModels")]
	[EndpointSummary("Get the car models of a make")]
	[EndpointDescription("Returns the car models of one make that the Dutch vehicle register (RDW) lists for passenger cars, the most registered first, each with the year of its first and last registration in the Netherlands (a year is null when the register has none). The make is the code from the reference data, for example tesla or mercedes-benz. A code that is well formed but has no model, such as other, and models that were never published give 200 with an empty list, so the phone lets the person type the model. A code that is not lower-case letters and digits joined by single hyphens, or is longer than 40 characters, is 400. The models are published once a month: the strong ETag is the hash of the published snapshot and the make code; the answer is private and may be reused for an hour (max-age=3600), then send If-None-Match to revalidate (304 with no body). Limited per account: 120 requests per minute with a burst of 30.")]
	[ProducesResponseType<VehicleModelsResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType(StatusCodes.Status304NotModified)]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> GetVehicleModels(string makeCode, CancellationToken cancellationToken)
	{
		var result = await Sender.Send(new GetVehicleModelsQuery(makeCode), cancellationToken).ConfigureAwait(false);
		return Answer(result, VehicleCatalogueMapper.ToResponse);
	}
	#endregion
}
