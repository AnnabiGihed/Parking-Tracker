using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.OccupiedSpaces.Queries.ReadOccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="ReadOccupiedSpacesQuery"/>: asks the server nothing while the client configuration says the feature is off.
///              A failed read is a failure, not an empty answer.
/// </summary>
public sealed class ReadOccupiedSpacesQueryHandler : IQueryHandler<ReadOccupiedSpacesQuery, IReadOnlyList<GeoPoint>>
{
	#region Fields
	/// <summary>
	/// The client configuration, which says whether the feature is on.
	/// </summary>
	private readonly IClientConfigProvider config;

	/// <summary>
	/// The port that reads the occupied spaces.
	/// </summary>
	private readonly IOccupiedSpaceClient client;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ReadOccupiedSpacesQueryHandler"/> class.
	/// </summary>
	/// <param name="config">The client configuration, which says whether the feature is on.</param>
	/// <param name="client">The port that reads the occupied spaces.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ReadOccupiedSpacesQueryHandler(IClientConfigProvider config, IOccupiedSpaceClient client)
	{
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(client);
		this.config = config;
		this.client = client;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<GeoPoint>>> Handle(ReadOccupiedSpacesQuery request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		return config.Current.OccupiedSpaces
			? await client.ReadAsync(new GeoBox(request.South, request.West, request.North, request.East), cancellationToken).ConfigureAwait(false)
			: Result.Success<IReadOnlyList<GeoPoint>>([]);
	}
	#endregion
}
