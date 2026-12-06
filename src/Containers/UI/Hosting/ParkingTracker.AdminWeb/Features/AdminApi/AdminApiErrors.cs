using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Features.AdminApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The failures of a call to the API as the pages show them. Each one pairs a code with a sentence an admin can read and
///              a <see cref="ResultExceptionType"/>; a call never throws for a status or a network failure, it returns one of these.
/// </summary>
public static class AdminApiErrors
{
	#region Constants
	/// <summary>
	/// The code of a call without a session or after the session ended.
	/// </summary>
	public const string SignedOutCode = "AdminApi.SignedOut";

	/// <summary>
	/// The code of a call the API refused with 401 or 403 after the token was renewed.
	/// </summary>
	public const string RefusedCode = "AdminApi.Refused";

	/// <summary>
	/// The code of a request the API found invalid (400).
	/// </summary>
	public const string ValidationCode = "AdminApi.Validation";

	/// <summary>
	/// The code of something the API does not know (404).
	/// </summary>
	public const string NotFoundCode = "AdminApi.NotFound";

	/// <summary>
	/// The code of a request that conflicts with the state of the data (409).
	/// </summary>
	public const string ConflictCode = "AdminApi.Conflict";

	/// <summary>
	/// The code of a request beyond the rate limit (429).
	/// </summary>
	public const string TooManyRequestsCode = "AdminApi.TooManyRequests";

	/// <summary>
	/// The code of every other failure: no answer, a server error or an answer that cannot be read.
	/// </summary>
	public const string UnavailableCode = "AdminApi.Unavailable";
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds the failure for a call made without a usable session.
	/// </summary>
	/// <returns>The error, coded <see cref="SignedOutCode"/>.</returns>
	public static Error SignedOut() => new(SignedOutCode, "Your session has ended. Sign in again.");

	/// <summary>
	/// Builds the failure for a call the API refused although the token was renewed.
	/// </summary>
	/// <returns>The error, coded <see cref="RefusedCode"/>.</returns>
	public static Error Refused() => new(RefusedCode, "The API refused this account.");

	/// <summary>
	/// Builds the failure for a request the API found invalid.
	/// </summary>
	/// <param name="message">What the API said, or a general sentence when it said nothing readable.</param>
	/// <returns>The error, coded <see cref="ValidationCode"/>.</returns>
	public static Error Validation(string message) => new(ValidationCode, message);

	/// <summary>
	/// Builds the failure for an unknown item.
	/// </summary>
	/// <returns>The error, coded <see cref="NotFoundCode"/>.</returns>
	public static Error NotFound() => new(NotFoundCode, "The API does not know this item.");

	/// <summary>
	/// Builds the failure for a request that conflicts with the data.
	/// </summary>
	/// <returns>The error, coded <see cref="ConflictCode"/>.</returns>
	public static Error Conflict() => new(ConflictCode, "The data changed or is in another state; reload and try again.");

	/// <summary>
	/// Builds the failure for a request beyond the rate limit.
	/// </summary>
	/// <returns>The error, coded <see cref="TooManyRequestsCode"/>.</returns>
	public static Error TooManyRequests() => new(TooManyRequestsCode, "Too many requests; wait a moment and try again.");

	/// <summary>
	/// Builds the failure for every other failure.
	/// </summary>
	/// <returns>The error, coded <see cref="UnavailableCode"/>.</returns>
	public static Error Unavailable() => new(UnavailableCode, "The API is not answering; try again later.");

	/// <summary>
	/// Builds a failed result with a value, typed by the code of the error.
	/// </summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <param name="error">The error.</param>
	/// <returns>The failure.</returns>
	public static Result<T> Failure<T>(Error error)
	{
		ArgumentNullException.ThrowIfNull(error);
		return TypeOf(error) is { } type ? Result.Failure<T>(error, type) : Result.Failure<T>(error);
	}

	/// <summary>
	/// Builds a failed result without a value, typed by the code of the error.
	/// </summary>
	/// <param name="error">The error.</param>
	/// <returns>The failure.</returns>
	public static Result Failure(Error error)
	{
		ArgumentNullException.ThrowIfNull(error);
		return TypeOf(error) is { } type ? Result.Failure(error, type) : Result.Failure(error);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Maps the code of an error to its failure type; an unavailable API has none of the typed kinds.
	/// </summary>
	/// <param name="error">The error.</param>
	/// <returns>The matching <see cref="ResultExceptionType"/>, or <see langword="null"/>.</returns>
	private static ResultExceptionType? TypeOf(Error error)
	{
		return error.Code switch
		{
			SignedOutCode => ResultExceptionType.AuthenticationRequired,
			RefusedCode => ResultExceptionType.AccessDenied,
			NotFoundCode => ResultExceptionType.NotFound,
			ConflictCode => ResultExceptionType.Conflict,
			ValidationCode => ResultExceptionType.ValidationError,
			_ => null,
		};
	}
	#endregion
}
