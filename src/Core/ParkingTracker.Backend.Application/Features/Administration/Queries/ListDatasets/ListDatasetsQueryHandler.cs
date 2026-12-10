using ParkingTracker.Backend.Application.Features.Administration.Abstractions;
using ParkingTracker.Backend.Application.Features.Administration.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Administration.Queries.ListDatasets;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="ListDatasetsQuery"/>: reads at most <see cref="Limit"/> snapshots, newest first, through the admin reader.
/// </summary>
public sealed class ListDatasetsQueryHandler : IQueryHandler<ListDatasetsQuery, IReadOnlyList<DatasetSummary>>
{
	#region Constants
	/// <summary>
	/// The most snapshots one answer lists.
	/// </summary>
	public const int Limit = 200;
	#endregion

	#region Fields
	/// <summary>
	/// Reads the snapshots.
	/// </summary>
	private readonly IAdminReader reader;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ListDatasetsQueryHandler"/> class.
	/// </summary>
	/// <param name="reader">Reads the snapshots.</param>
	/// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
	public ListDatasetsQueryHandler(IAdminReader reader)
	{
		ArgumentNullException.ThrowIfNull(reader);
		this.reader = reader;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<DatasetSummary>>> Handle(ListDatasetsQuery request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		AreaCode? area = null;
		if (request.Area is not null)
		{
			var parsed = AreaCode.Create(request.Area);
			if (parsed.IsFailure)
			{
				return Result.Failure<IReadOnlyList<DatasetSummary>>(parsed.Error, parsed.ResultExceptionType);
			}

			area = parsed.Value;
		}

		var filter = new DatasetFilter(area, request.Source, request.Status);
		return Result.Success(await reader.ListDatasetsAsync(filter, Limit, cancellationToken).ConfigureAwait(false));
	}
	#endregion
}
