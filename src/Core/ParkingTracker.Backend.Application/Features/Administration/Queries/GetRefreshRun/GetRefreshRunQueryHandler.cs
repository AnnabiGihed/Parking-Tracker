using ParkingTracker.Backend.Application.Features.Administration.Abstractions;
using ParkingTracker.Backend.Application.Features.Administration.Models;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Administration.Queries.GetRefreshRun;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetRefreshRunQuery"/>: reads the run with its fetches; an unknown run is a not-found failure.
/// </summary>
public sealed class GetRefreshRunQueryHandler : IQueryHandler<GetRefreshRunQuery, RunDetail>
{
	#region Fields
	/// <summary>
	/// Reads the run.
	/// </summary>
	private readonly IAdminReader reader;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetRefreshRunQueryHandler"/> class.
	/// </summary>
	/// <param name="reader">Reads the run.</param>
	/// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
	public GetRefreshRunQueryHandler(IAdminReader reader)
	{
		ArgumentNullException.ThrowIfNull(reader);
		this.reader = reader;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<RunDetail>> Handle(GetRefreshRunQuery request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		var run = await reader.FindRunAsync(request.RunId, cancellationToken).ConfigureAwait(false);
		return run is null
			? Result.Failure<RunDetail>(PublicationErrors.RunNotFound, ResultExceptionType.NotFound)
			: Result.Success(run);
	}
	#endregion
}
