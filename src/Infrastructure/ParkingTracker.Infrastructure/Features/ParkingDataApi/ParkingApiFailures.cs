using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.ParkingDataApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Builds the failures of the parking data API as the phone's adapter reports them. The messages follow the wording of
///              <c>SourceFailures</c> (the name of the data, then what went wrong, for example <c>parking.brussels HTTP 500</c>) so
///              that the decision engine shows them inside a "can't verify" answer like those of any failed source. Data that is out
///              of date is its own code; every other failure is <c>ParkingApi.Unavailable</c>.
/// </summary>
internal static class ParkingApiFailures
{
	#region Constants
	/// <summary>
	/// The code of data the server answered as not fresh, or that has a dataset which is not fresh.
	/// </summary>
	public const string StaleCode = "ParkingApi.Stale";

	/// <summary>
	/// The code of every other failure: no answer, an error status or an answer that cannot be read.
	/// </summary>
	public const string UnavailableCode = "ParkingApi.Unavailable";
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds the failure for data that is not fresh.
	/// </summary>
	/// <param name="what">The name of the data in messages.</param>
	/// <returns>The error, coded <c>ParkingApi.Stale</c>.</returns>
	public static Error Stale(string what) => new(StaleCode, $"{what} out of date"); // not-user-text: failure message for the log, the app shows its own text for the error code

	/// <summary>
	/// Builds the failure for an HTTP error status other than the stale answer.
	/// </summary>
	/// <param name="what">The name of the data in messages.</param>
	/// <param name="httpStatus">The HTTP status code.</param>
	/// <returns>The error, coded <c>ParkingApi.Unavailable</c>.</returns>
	public static Error HttpStatus(string what, int httpStatus) => new(UnavailableCode, $"{what} HTTP {httpStatus}");

	/// <summary>
	/// Builds the failure for an answer that cannot be read.
	/// </summary>
	/// <param name="what">The name of the data in messages.</param>
	/// <returns>The error, coded <c>ParkingApi.Unavailable</c>.</returns>
	public static Error BadResponse(string what) => new(UnavailableCode, $"{what}: unexpected answer"); // not-user-text: failure message for the log, the app shows its own text for the error code

	/// <summary>
	/// Builds the failure for a request that took longer than the limit of the HTTP client.
	/// </summary>
	/// <param name="what">The name of the data in messages.</param>
	/// <returns>The error, coded <c>ParkingApi.Unavailable</c>.</returns>
	public static Error TimedOut(string what) => new(UnavailableCode, $"{what} timed out"); // not-user-text: failure message for the log, the app shows its own text for the error code

	/// <summary>
	/// Builds the failure for a request that could not reach the server.
	/// </summary>
	/// <param name="what">The name of the data in messages.</param>
	/// <returns>The error, coded <c>ParkingApi.Unavailable</c>.</returns>
	public static Error Unreachable(string what) => new(UnavailableCode, $"{what} unreachable");

	/// <summary>
	/// Builds the failure for an official document the server has not stored as a downloaded PDF.
	/// </summary>
	/// <param name="what">The name of the data in messages.</param>
	/// <returns>The error, coded <c>ParkingApi.Unavailable</c>.</returns>
	public static Error NotStored(string what) => new(UnavailableCode, $"{what} document not stored"); // not-user-text: failure message for the log, the app shows its own text for the error code
	#endregion
}
