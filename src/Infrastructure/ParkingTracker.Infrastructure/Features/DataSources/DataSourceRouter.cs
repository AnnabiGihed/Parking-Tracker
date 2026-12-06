using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.DataSources.Abstractions;
using ParkingTracker.Infrastructure.Features.ParkingDataApi;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.DataSources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The rule every mode-switching source client follows (ADR-0016, ADR-0024, architecture 5.9). Inside a decision the path is the
///              one <c>DataSourceFallbackBehavior</c> chose: upstream reads the upstream client; the API path reads the API client and
///              records <c>ParkingApi.Stale</c> and <c>ParkingApi.Unavailable</c> on the attempt, so that the behavior can run the whole
///              decision again on upstream, and returns the failure as it is, never an earlier answer and never "free". Outside a
///              decision (the shared official-list check) the mode of the server decides, and in <c>ApiWithUpstreamFallback</c> a call that
///              failed on the API with one of those two codes is made once on upstream and the fallback is logged. No other failure
///              causes a fallback.
/// </summary>
internal sealed partial class DataSourceRouter
{
	#region Fields
	/// <summary>
	/// The configuration that holds the data source mode.
	/// </summary>
	private readonly IClientConfigProvider config;

	/// <summary>
	/// Says which path the decision of this flow reads from.
	/// </summary>
	private readonly IDataSourceChoice choice;

	/// <summary>
	/// Remembers which path answered, for the emulator test.
	/// </summary>
	private readonly IDataSourceLog sourceLog;

	/// <summary>
	/// The log of the app.
	/// </summary>
	private readonly ILogger<DataSourceRouter> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DataSourceRouter"/> class.
	/// </summary>
	/// <param name="config">The configuration that holds the data source mode.</param>
	/// <param name="choice">Says which path the decision of this flow reads from.</param>
	/// <param name="sourceLog">Remembers which path answered.</param>
	/// <param name="logger">The log of the app.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public DataSourceRouter(IClientConfigProvider config, IDataSourceChoice choice, IDataSourceLog sourceLog, ILogger<DataSourceRouter> logger)
	{
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(choice);
		ArgumentNullException.ThrowIfNull(sourceLog);
		ArgumentNullException.ThrowIfNull(logger);
		this.config = config;
		this.choice = choice;
		this.sourceLog = sourceLog;
		this.logger = logger;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Runs one call of a source port on the path that applies.
	/// </summary>
	/// <typeparam name="T">The value of the call.</typeparam>
	/// <param name="upstream">Makes the call on the upstream client.</param>
	/// <param name="api">Makes the call on the API client.</param>
	/// <returns>A task with the result of the path that applies.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public async Task<Result<T>> RouteAsync<T>(Func<Task<Result<T>>> upstream, Func<Task<Result<T>>> api)
	{
		ArgumentNullException.ThrowIfNull(upstream);
		ArgumentNullException.ThrowIfNull(api);
		var attempt = choice.Current;
		if (attempt is not null)
		{
			return await RouteInDecisionAsync(attempt, upstream, api).ConfigureAwait(false);
		}

		var mode = config.Current.Mode;
		if (mode == DataSourceMode.Upstream)
		{
			return await upstream().ConfigureAwait(false);
		}

		var result = await api().ConfigureAwait(false);
		if (mode != DataSourceMode.ApiWithUpstreamFallback || !IsApiFailure(result))
		{
			return result;
		}

		sourceLog.Add($"fallback {result.Error.Code}");
		LogFallback(logger, result.Error.Code);
		return await upstream().ConfigureAwait(false);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Runs a call inside a decision, on the path of its attempt.
	/// </summary>
	/// <typeparam name="T">The value of the call.</typeparam>
	/// <param name="attempt">The attempt of the decision.</param>
	/// <param name="upstream">Makes the call on the upstream client.</param>
	/// <param name="api">Makes the call on the API client.</param>
	/// <returns>A task with the result.</returns>
	private static async Task<Result<T>> RouteInDecisionAsync<T>(DataSourceAttempt attempt, Func<Task<Result<T>>> upstream, Func<Task<Result<T>>> api)
	{
		if (attempt.Path == DataSourcePath.Upstream)
		{
			return await upstream().ConfigureAwait(false);
		}

		// The decision already failed on the API and will be rerun on upstream, so another call would only wait for another timeout.
		var failures = attempt.Failures;
		if (failures.Count > 0)
		{
			return Result.Failure<T>(new Error(failures[0], "The API already failed for this decision."));
		}

		var result = await api().ConfigureAwait(false);
		if (IsApiFailure(result))
		{
			attempt.RecordFailure(result.Error.Code);
		}

		return result;
	}

	/// <summary>
	/// Tells whether a result is one of the two failures that make the API path give way to upstream.
	/// </summary>
	/// <typeparam name="T">The value of the call.</typeparam>
	/// <param name="result">The result.</param>
	/// <returns><see langword="true"/> for <c>ParkingApi.Stale</c> and <c>ParkingApi.Unavailable</c>.</returns>
	private static bool IsApiFailure<T>(Result<T> result)
	{
		return result.IsFailure
			&& (string.Equals(result.Error.Code, ParkingApiFailures.StaleCode, StringComparison.Ordinal)
				|| string.Equals(result.Error.Code, ParkingApiFailures.UnavailableCode, StringComparison.Ordinal));
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs that a call was made again on the upstream services.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="code">The code of the failure on the API.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "A source call fell back to the upstream services after the API failed: {Code}")]
	private static partial void LogFallback(ILogger logger, string code);
	#endregion
}
