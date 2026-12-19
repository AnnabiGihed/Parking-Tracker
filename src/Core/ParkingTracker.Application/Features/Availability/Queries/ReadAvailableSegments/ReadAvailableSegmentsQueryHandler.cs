using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.Availability.Models;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.Availability.Queries.ReadAvailableSegments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="ReadAvailableSegmentsQuery"/>: reads nothing while the client configuration says the feature is off, and
///              otherwise turns the answer of the server into one of three states. An area that is not enabled gives no signal and never
///              means full. A failed read is a failure, not an empty answer.
/// </summary>
public sealed class ReadAvailableSegmentsQueryHandler : IQueryHandler<ReadAvailableSegmentsQuery, AvailableSegments>
{
	#region Fields
	/// <summary>
	/// The client configuration, which says whether the feature is on.
	/// </summary>
	private readonly IClientConfigProvider config;

	/// <summary>
	/// The port that reads the availability.
	/// </summary>
	private readonly IAvailabilityReadClient client;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ReadAvailableSegmentsQueryHandler"/> class.
	/// </summary>
	/// <param name="config">The client configuration, which says whether the feature is on.</param>
	/// <param name="client">The port that reads the availability.</param>
	public ReadAvailableSegmentsQueryHandler(IClientConfigProvider config, IAvailabilityReadClient client)
	{
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(client);
		this.config = config;
		this.client = client;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<AvailableSegments>> Handle(ReadAvailableSegmentsQuery request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		if (!config.Current.Availability)
		{
			return Result.Success(new AvailableSegments(AvailabilityLayerState.Off, new HashSet<string>(StringComparer.Ordinal), TimeSpan.Zero));
		}

		var read = await client.ReadAsync(new GeoBox(request.South, request.West, request.North, request.East), cancellationToken).ConfigureAwait(false);
		if (read.IsFailure)
		{
			return Result.Failure<AvailableSegments>(read.Error);
		}

		var answer = read.Value;
		var keys = answer.Available.ToHashSet(StringComparer.Ordinal);
		var state = StateOf(answer, keys);
		return Result.Success(new AvailableSegments(state, state == AvailabilityLayerState.Showing ? keys : new HashSet<string>(StringComparer.Ordinal), answer.Lifetime));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells the three states apart: no signal for the area, no spot freed recently, spots freed.
	/// </summary>
	/// <param name="answer">The answer of the server.</param>
	/// <param name="keys">The keys of its available segments.</param>
	/// <returns>The state of the area.</returns>
	private static AvailabilityLayerState StateOf(AvailabilityRead answer, HashSet<string> keys)
	{
		if (answer.EnabledAreas.Count == 0)
		{
			return AvailabilityLayerState.NotEnabled;
		}

		return keys.Count == 0 ? AvailabilityLayerState.NoRecentSpot : AvailabilityLayerState.Showing;
	}
	#endregion
}
