using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;

namespace ParkingTracker.RefreshJobs.Features.Refresh.Downloads;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tells which failure codes a later attempt can fix, so only those are retried (architecture 5.6): a timeout, an
///              unavailable service (5xx, 408, 429, the network) and a busy area. A bad answer, a refusal, a page or size limit and a
///              rejection by the guard are not transient: asking again gives the same answer.
/// </summary>
public static class TransientFailures
{
	#region Public Methods
	/// <summary>
	/// Tells whether a failure code is transient.
	/// </summary>
	/// <param name="code">The failure code.</param>
	/// <returns><see langword="true"/> for a timeout, an unavailable service or a busy area.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="code"/> is <see langword="null"/>.</exception>
	public static bool IsTransient(FailureCode code)
	{
		ArgumentNullException.ThrowIfNull(code);
		return code.Value.EndsWith(".Timeout", StringComparison.Ordinal)
			|| code.Value.EndsWith(".Unavailable", StringComparison.Ordinal)
			|| string.Equals(code.Value, PublicationErrors.AreaBusyCode, StringComparison.Ordinal);
	}
	#endregion
}
