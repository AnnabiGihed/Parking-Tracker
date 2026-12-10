using ParkingTracker.Backend.Application.Features.Administration.Abstractions;
using ParkingTracker.Backend.Application.Features.Administration.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Administration.Queries.ListRefreshRuns;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="ListRefreshRunsQuery"/>: reads one page of <see cref="PageSize"/> runs, newest first, through the admin reader.
/// </summary>
public sealed class ListRefreshRunsQueryHandler : IQueryHandler<ListRefreshRunsQuery, PagedResult<RunSummary>>
{
	#region Constants
	/// <summary>
	/// The number of runs on a page.
	/// </summary>
	public const int PageSize = 50;
	#endregion

	#region Fields
	/// <summary>
	/// Reads the runs.
	/// </summary>
	private readonly IAdminReader reader;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ListRefreshRunsQueryHandler"/> class.
	/// </summary>
	/// <param name="reader">Reads the runs.</param>
	/// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
	public ListRefreshRunsQueryHandler(IAdminReader reader)
	{
		ArgumentNullException.ThrowIfNull(reader);
		this.reader = reader;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<PagedResult<RunSummary>>> Handle(ListRefreshRunsQuery request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		AreaCode? area = null;
		if (request.Area is not null)
		{
			var parsed = AreaCode.Create(request.Area);
			if (parsed.IsFailure)
			{
				return Result.Failure<PagedResult<RunSummary>>(parsed.Error, parsed.ResultExceptionType);
			}

			area = parsed.Value;
		}

		var filter = new RunFilter(area, request.Status, request.From?.UtcDateTime, request.To?.UtcDateTime, request.Page, PageSize);
		return Result.Success(await reader.ListRunsAsync(filter, cancellationToken).ConfigureAwait(false));
	}
	#endregion
}
