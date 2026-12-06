using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.DataSources.Abstractions;
using ParkingTracker.Application.Features.MapLayers.Queries.GetMapLayers;
using ParkingTracker.Application.Features.Sectors.Queries.GetMailles;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Application.Features.SpotDecisions.Queries.FindFreeSpots;
using ParkingTracker.Application.Features.SpotDecisions.Queries.GetAreaStatuses;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.Application.Features.DataSources.Behaviors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The pipeline behavior that gives one decision one source (ADR-0016, ADR-0024, architecture 5.9). It wraps the five queries
///              that read parking data (DecideSpot, FindFreeSpots, GetAreaStatuses, GetMapLayers, GetMailles) and picks the path from
///              the data source mode: <c>Upstream</c> runs the handler on the upstream services; <c>Api</c> runs it on the API;
///              <c>ApiWithUpstreamFallback</c> runs it on the API and, when any source client recorded that the API data was out of date
///              or unavailable, discards that run and runs the whole handler again on the upstream services. A decision therefore never
///              mixes the two, and the answer of a failed API run is never shown. The fallback happens only for those two failures
///              (never for a 401 as such, which the clients report as unavailable, nor for a cancel by the caller) and is logged. The
///              worst case takes the time limit of the API (12 s) plus the time of the upstream run. A query already inside a decision
///              uses that decision's path; every other request passes through.
/// </summary>
/// <typeparam name="TRequest">The request type.</typeparam>
/// <typeparam name="TResponse">The response type.</typeparam>
public sealed partial class DataSourceFallbackBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
	where TRequest : notnull
{
	#region Fields
	/// <summary>
	/// Says which path the decision of this flow reads from.
	/// </summary>
	private readonly IDataSourceChoice choice;

	/// <summary>
	/// The configuration that holds the data source mode.
	/// </summary>
	private readonly IClientConfigProvider config;

	/// <summary>
	/// Remembers which path answered, for the emulator test.
	/// </summary>
	private readonly IDataSourceLog sourceLog;

	/// <summary>
	/// The log of the app.
	/// </summary>
	private readonly ILogger<DataSourceFallbackBehavior<TRequest, TResponse>> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DataSourceFallbackBehavior{TRequest, TResponse}"/> class.
	/// </summary>
	/// <param name="choice">Says which path the decision of this flow reads from.</param>
	/// <param name="config">The configuration that holds the data source mode.</param>
	/// <param name="sourceLog">Remembers which path answered.</param>
	/// <param name="logger">The log of the app.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public DataSourceFallbackBehavior(IDataSourceChoice choice, IClientConfigProvider config, IDataSourceLog sourceLog, ILogger<DataSourceFallbackBehavior<TRequest, TResponse>> logger)
	{
		ArgumentNullException.ThrowIfNull(choice);
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(sourceLog);
		ArgumentNullException.ThrowIfNull(logger);
		this.choice = choice;
		this.config = config;
		this.sourceLog = sourceLog;
		this.logger = logger;
	}
	#endregion

	#region IPipelineBehavior Implementation
	/// <inheritdoc />
	public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(next);
		if (!IsDecision(request) || choice.Current is not null)
		{
			return await next(cancellationToken).ConfigureAwait(false);
		}

		var mode = config.Current.Mode;
		if (mode == DataSourceMode.Upstream)
		{
			return await RunOnUpstreamAsync(next, cancellationToken).ConfigureAwait(false);
		}

		TResponse response;
		IReadOnlyList<string> failures;
		using (var attempt = choice.Begin(DataSourcePath.Api))
		{
			response = await next(cancellationToken).ConfigureAwait(false);
			failures = attempt.Failures;
		}

		if (failures.Count == 0)
		{
			sourceLog.Add("api");
			return response;
		}

		var codes = string.Join(',', failures.Distinct(StringComparer.Ordinal));
		if (mode == DataSourceMode.Api)
		{
			sourceLog.Add($"api-failed {codes}");
			return response;
		}

		sourceLog.Add($"fallback {codes}");
		LogFallback(logger, typeof(TRequest).Name, codes);
		return await RunOnUpstreamAsync(next, cancellationToken).ConfigureAwait(false);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether a request is one of the five queries that read parking data.
	/// </summary>
	/// <param name="request">The request.</param>
	/// <returns><see langword="true"/> when the request is a decision.</returns>
	private static bool IsDecision(TRequest request)
	{
		return request is DecideSpotQuery or FindFreeSpotsQuery or GetAreaStatusesQuery or GetMapLayersQuery or GetMaillesQuery;
	}

	/// <summary>
	/// Runs the rest of the pipeline with every source read from the upstream services.
	/// </summary>
	/// <param name="next">The rest of the pipeline.</param>
	/// <param name="cancellationToken">A token to cancel the operation.</param>
	/// <returns>A task with the response.</returns>
	private async Task<TResponse> RunOnUpstreamAsync(RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
	{
		using var attempt = choice.Begin(DataSourcePath.Upstream);
		var response = await next(cancellationToken).ConfigureAwait(false);
		sourceLog.Add("upstream");
		return response;
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs that a decision was made again on the upstream services.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="request">The name of the query.</param>
	/// <param name="codes">The codes of the failures of the API run.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "{Request} fell back to the upstream services after the API failed: {Codes}")]
	private static partial void LogFallback(ILogger logger, string request, string codes);
	#endregion
}
