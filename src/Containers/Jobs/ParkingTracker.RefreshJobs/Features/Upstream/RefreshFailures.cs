using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.RefreshJobs.Features.Upstream;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The failures only the server downloads know, next to the ones of <see cref="SourceFailures"/>: an answer the service
///              refused with a status that is not worth retrying, an answer larger than the limit, a layer with more pages than
///              the limit, and the two ways a City sector document can fail the builder (ADR-0043 step 11): it cannot be read, or it
///              lists far fewer streets than the sector it replaces. None of them is transient.
/// </summary>
public static class RefreshFailures
{
	#region Static Instances
	/// <summary>
	/// A layer has more pages than the limit.
	/// </summary>
	public static readonly Error PageLimit = new("Refresh.PageLimit", "A source has more pages than the limit allows.");

	/// <summary>
	/// An answer is larger than the limit.
	/// </summary>
	public static readonly Error ResponseTooLarge = new("Refresh.ResponseTooLarge", "An answer is larger than the limit allows.");

	/// <summary>
	/// A City sector document is a PDF that cannot be read as text.
	/// </summary>
	public static readonly Error CitySectorUnreadable = new("Refresh.CitySectorUnreadable", "A City sector document cannot be read.");

	/// <summary>
	/// A City sector document lists far fewer streets than the published sector, which is more likely a misread document than a City
	/// that removed a fifth of a sector.
	/// </summary>
	public static readonly Error CitySectorStreetsDropped = new("Refresh.CitySectorStreetsDropped", "A City sector document lists far fewer streets than the published sector.");
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds the failure for a status that says the request is wrong, for example 404, which a retry would not fix.
	/// </summary>
	/// <param name="source">The service that answered.</param>
	/// <param name="what">The name of the data in messages.</param>
	/// <param name="httpStatus">The HTTP status code.</param>
	/// <returns>The error, coded <c>&lt;Source&gt;.Refused</c>.</returns>
	public static Error Refused(UpstreamService source, string what, int httpStatus) => new($"{source}.Refused", $"{what} HTTP {httpStatus}");
	#endregion
}
