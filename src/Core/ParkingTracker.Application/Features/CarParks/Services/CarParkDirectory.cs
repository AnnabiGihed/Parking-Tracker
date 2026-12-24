using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ParkingTracker.Application.Features.CarParks.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using SavedPlacesList = ParkingTracker.Domain.Features.SavedPlaces.Aggregates.SavedPlaces;

namespace ParkingTracker.Application.Features.CarParks.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The list of car parks in memory (ADR-0055). It reads the same tiles of the whole region on every phone, on a fixed
///              rhythm that does not follow the trips, so that the requests say nothing about where or when someone drives. A list is
///              taken only when every tile answered: with a tile missing, the wrong car park could look like the nearest one.
///              One instance for the app; it may be used from any thread.
/// </summary>
public sealed partial class CarParkDirectory : ICarParkDirectory, IDisposable
{
	#region Constants
	/// <summary>
	/// How many rows and columns of tiles cover the region; a tile stays within the largest box that the API answers.
	/// </summary>
	private const int TilesPerSide = 4;
	#endregion

	#region Static Instances
	/// <summary>
	/// The time between two readings after a complete one.
	/// </summary>
	public static readonly TimeSpan RefreshEvery = TimeSpan.FromHours(24);

	/// <summary>
	/// The time before the next reading after one that failed, for example without a connection.
	/// </summary>
	public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(15);
	#endregion

	#region Fields
	/// <summary>
	/// Creates the scope that the client is taken from.
	/// </summary>
	private readonly IServiceScopeFactory scopes;

	/// <summary>
	/// The clock of the rhythm.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The log, where a failed reading goes.
	/// </summary>
	private readonly ILogger<CarParkDirectory> logger;

	/// <summary>
	/// Guards <see cref="running"/>.
	/// </summary>
	private readonly Lock gate = new();

	/// <summary>
	/// The last complete list.
	/// </summary>
	private volatile IReadOnlyList<CarPark> carParks = [];

	/// <summary>
	/// Ends the reading that runs, or <see langword="null"/> when none does.
	/// </summary>
	private CancellationTokenSource? running;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarParkDirectory"/> class.
	/// </summary>
	/// <param name="scopes">Creates the scope that the client is taken from.</param>
	/// <param name="clock">The clock of the rhythm.</param>
	/// <param name="logger">The log, where a failed reading goes.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CarParkDirectory(IServiceScopeFactory scopes, TimeProvider clock, ILogger<CarParkDirectory> logger)
	{
		ArgumentNullException.ThrowIfNull(scopes);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.scopes = scopes;
		this.clock = clock;
		this.logger = logger;
	}
	#endregion

	#region ICarParkDirectory Implementation
	/// <inheritdoc />
	public IReadOnlyList<CarPark> CarParks => carParks;

	/// <inheritdoc />
	public void StartReading()
	{
		lock (gate)
		{
			if (running is not null)
			{
				return;
			}

			var source = new CancellationTokenSource();
			running = source;

			// Read here: stopping disposes the source, perhaps before the task begins. The task ends with the token and logs its failures.
			var token = source.Token;
			_ = Task.Run(() => RunAsync(token), CancellationToken.None);
		}
	}

	/// <inheritdoc />
	public void StopReading()
	{
		lock (gate)
		{
			running?.Cancel();
			running?.Dispose();
			running = null;
		}
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose() => StopReading();
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the list again and again until it is cancelled.
	/// </summary>
	/// <param name="cancellationToken">Ends the rhythm.</param>
	/// <returns>A task that completes when it was cancelled.</returns>
	private async Task RunAsync(CancellationToken cancellationToken)
	{
		try
		{
			while (true)
			{
				var isComplete = await RefreshSafelyAsync(cancellationToken).ConfigureAwait(false);
				await Task.Delay(isComplete ? RefreshEvery : RetryAfter, clock, cancellationToken).ConfigureAwait(false);
			}
		}
		catch (OperationCanceledException)
		{
			// Cancelling is how the reading ends.
		}
	}

	/// <summary>
	/// Reads the list once and logs what goes wrong, so that the rhythm survives it.
	/// </summary>
	/// <param name="cancellationToken">Cancels the requests.</param>
	/// <returns>A task with <see langword="true"/> when a complete list was read.</returns>
	private async Task<bool> RefreshSafelyAsync(CancellationToken cancellationToken)
	{
		try
		{
			return await RefreshAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception)
		{
			LogReadThrew(logger, exception);
			return false;
		}
	}

	/// <summary>
	/// Reads every tile and replaces the list when all of them answered.
	/// </summary>
	/// <param name="cancellationToken">Cancels the requests.</param>
	/// <returns>A task with <see langword="true"/> when the list was replaced.</returns>
	private async Task<bool> RefreshAsync(CancellationToken cancellationToken)
	{
		using var scope = scopes.CreateScope();
		var client = scope.ServiceProvider.GetRequiredService<IMobilityLayersClient>();
		var found = new List<CarPark>();
		foreach (var tile in Tiles())
		{
			var answer = await client.GetCarParksAsync(tile, cancellationToken).ConfigureAwait(false);
			if (answer.IsFailure)
			{
				LogReadFailed(logger, answer.Error.Code);
				return false;
			}

			found.AddRange(answer.Value);
		}

		// A car park on the edge of two tiles comes twice, and would count as its own nearest neighbour.
		carParks = [.. found.Distinct()];
		return true;
	}

	/// <summary>
	/// Cuts the region into tiles.
	/// </summary>
	/// <returns>The tiles, which cover the region without a gap.</returns>
	private static IEnumerable<GeoBox> Tiles()
	{
		var region = SavedPlacesList.BrusselsBox;
		var height = (region.North - region.South) / TilesPerSide;
		var width = (region.East - region.West) / TilesPerSide;
		for (var row = 0; row < TilesPerSide; row++)
		{
			for (var column = 0; column < TilesPerSide; column++)
			{
				var south = region.South + (row * height);
				var west = region.West + (column * width);
				yield return new GeoBox(south, west, Math.Min(south + height, region.North), Math.Min(west + width, region.East));
			}
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs that a tile could not be read.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="code">The code of the failure.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Reading the car parks failed ({Code}); the last complete list stays")]
	private static partial void LogReadFailed(ILogger logger, string code);

	/// <summary>
	/// Logs that reading the car parks threw.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="exception">What went wrong.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Reading the car parks failed; the last complete list stays")]
	private static partial void LogReadThrew(ILogger logger, Exception exception);
	#endregion
}
