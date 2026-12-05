using ParkingTracker.Backend.Application.Features.Administration.Abstractions;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Administration.Queries.AreAllMunicipalRunsSucceeded;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="AreAllMunicipalRunsSucceededQuery"/>: asks the reader whether the set of daily municipal runs of the
///              date is complete.
/// </summary>
public sealed class AreAllMunicipalRunsSucceededQueryHandler : IQueryHandler<AreAllMunicipalRunsSucceededQuery, bool>
{
	#region Fields
	/// <summary>
	/// Reads the runs.
	/// </summary>
	private readonly IAdminReader reader;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AreAllMunicipalRunsSucceededQueryHandler"/> class.
	/// </summary>
	/// <param name="reader">Reads the runs.</param>
	/// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
	public AreAllMunicipalRunsSucceededQueryHandler(IAdminReader reader)
	{
		ArgumentNullException.ThrowIfNull(reader);
		this.reader = reader;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<bool>> Handle(AreAllMunicipalRunsSucceededQuery request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		var complete = await reader.AreAllMunicipalDailyRunsSucceededAsync(request.ScheduledForDate, cancellationToken).ConfigureAwait(false);
		return Result.Success(complete);
	}
	#endregion
}
