using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetReferenceData;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.PublishedDecisions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Gives the engine on the server, in the API and in the shadow comparison, the reference data that the server publishes (ADR-0043), through the same query as
///              <c>GET /api/v1/reference-data</c>, since the phone no longer ships the files. A source that was never published is a failure,
///              never an empty set.
/// </summary>
public sealed class PublishedReferenceData : IReferenceData
{
	#region Fields
	/// <summary>
	/// Sends the query.
	/// </summary>
	private readonly ISender sender;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PublishedReferenceData"/> class.
	/// </summary>
	/// <param name="sender">Sends the query.</param>
	/// <exception cref="ArgumentNullException"><paramref name="sender"/> is <see langword="null"/>.</exception>
	public PublishedReferenceData(ISender sender)
	{
		ArgumentNullException.ThrowIfNull(sender);
		this.sender = sender;
	}
	#endregion

	#region IReferenceData Implementation
	/// <inheritdoc />
	public async Task<Result<ReferenceDataSet>> GetReferenceDataAsync(CancellationToken cancellationToken = default)
	{
		var answer = await sender.Send(new GetReferenceDataQuery(), cancellationToken).ConfigureAwait(false);
		return answer.IsFailure || answer.Value.Rows.Count != 1
			? Result.Failure<ReferenceDataSet>(AccountErrors.ReferenceDataUnavailable())
			: Result.Success(answer.Value.Rows[0]);
	}
	#endregion
}
