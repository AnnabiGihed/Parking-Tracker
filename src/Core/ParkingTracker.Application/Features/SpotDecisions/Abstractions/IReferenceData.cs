using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.SpotDecisions.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Port that gives the Application layer the reference data (municipalities, sectors, tolerance
///              agreements, vehicle makes) that the API publishes (ADR-0043); the phone ships none.
/// </summary>
public interface IReferenceData
{
	#region Methods
	/// <summary>
	/// Returns the reference data, held in memory for the life of the process and revalidated with the server's entity tag.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the data set, or a failure with the code <c>ReferenceData.Unavailable</c> when the API cannot give it; never an empty set.</returns>
	Task<Result<ReferenceDataSet>> GetReferenceDataAsync(CancellationToken cancellationToken = default);
	#endregion
}
