using ParkingTracker.Backend.Application.Features.DataHealth.Queries.GetDataHealth;
using ParkingTracker.Contracts.Features.Health;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ApiService.Features.Health;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The anonymous <c>GET /health/data</c> endpoint for the monitor: 200 when every required dataset of every
///              coverage area is Fresh, 503 otherwise (and when no area exists), with the status per area and source and no
///              moments. It sits beside the other health endpoints, under the same rate limit, and is not part of the OpenAPI
///              contract.
/// </summary>
public static class DataHealthEndpoint
{
	#region Constants
	/// <summary>
	/// The path of the endpoint.
	/// </summary>
	public const string Path = "/health/data";

	/// <summary>
	/// The status of an answer in which everything is Fresh.
	/// </summary>
	public const string Healthy = "Healthy";

	/// <summary>
	/// The status of any other answer.
	/// </summary>
	public const string Degraded = "Degraded";
	#endregion

	#region Public Methods
	/// <summary>
	/// Maps the endpoint.
	/// </summary>
	/// <param name="endpoints">The route builder, which already carries the health rate limit and anonymous access.</param>
	/// <returns>The same route builder.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="endpoints"/> is <see langword="null"/>.</exception>
	public static IEndpointRouteBuilder MapDataHealth(this IEndpointRouteBuilder endpoints)
	{
		ArgumentNullException.ThrowIfNull(endpoints);
		_ = endpoints.MapGet(Path, ReadAsync).ExcludeFromDescription();
		return endpoints;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the freshness and builds the answer.
	/// </summary>
	/// <param name="sender">Sends the query.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 or 503 with the status per area and source.</returns>
	private static async Task<IResult> ReadAsync(ISender sender, CancellationToken cancellationToken)
	{
		var result = await sender.Send(new GetDataHealthQuery(), cancellationToken).ConfigureAwait(false);
		if (result.IsFailure)
		{
			return Results.Json(new DataHealthResponse(Degraded, []), statusCode: StatusCodes.Status503ServiceUnavailable);
		}

		var areas = result.Value
			.GroupBy(entry => entry.Area.Value, StringComparer.Ordinal)
			.OrderBy(group => group.Key, StringComparer.Ordinal)
			.Select(group => new DataHealthAreaResponse(group.Key, group.Select(entry => new DataHealthSourceResponse(entry.Source.ToString(), entry.Status.ToString())).ToList()))
			.ToList();
		var healthy = result.Value.Count > 0 && result.Value.All(entry => entry.Status == FreshnessStatus.Fresh);
		return Results.Json(new DataHealthResponse(healthy ? Healthy : Degraded, areas), statusCode: healthy ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
	}
	#endregion
}
