using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Errors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The errors of the data queries. The code of the stale error is the problem type of the API (architecture 3.3): the
///              answer is refused instead of served whenever a dataset it needs is stale, failing or missing.
/// </summary>
public static class PublishedDataErrors
{
	#region Constants
	/// <summary>
	/// The code of the error of data that is not fresh, which is also the problem type of the <c>503</c> answer.
	/// </summary>
	public const string StaleCode = "parking-data-stale";

	/// <summary>
	/// The code of the error of a bounding box that is malformed or outside the limits.
	/// </summary>
	public const string BoundingBoxInvalidCode = "BoundingBox.Invalid";

	/// <summary>
	/// The code of the error of a box that holds more rows than one answer may carry, which is also the problem type of the <c>413</c> answer.
	/// </summary>
	public const string BoxTooLargeCode = "box-too-large";

	/// <summary>
	/// The code of the error of an <c>at</c> that is not a moment.
	/// </summary>
	public const string MomentInvalidCode = "Moment.Invalid";

	/// <summary>
	/// The reason an <c>at</c> is refused, in the validator and in the error; it never repeats the value.
	/// </summary>
	public const string MomentMessage = "The at value must be an ISO 8601 moment, for example 2026-12-02T09:30:00+01:00."; // not-user-text: the message of the error, never sent; the answer text is in ErrorTexts and ValidationTexts
	#endregion

	#region Static Instances
	/// <summary>
	/// The box holds more rows than the cap of its source: the caller sends a smaller box. The message never repeats the box.
	/// </summary>
	public static readonly Error BoxTooLarge = new(BoxTooLargeCode, "The bounding box holds more rows than one answer carries. Send a smaller box.");

	/// <summary>
	/// The <c>at</c> is not an ISO 8601 moment.
	/// </summary>
	public static readonly Error MomentInvalid = new(MomentInvalidCode, MomentMessage);
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates the error of data that is not fresh.
	/// </summary>
	/// <param name="detail">What is out of date, without private data.</param>
	/// <returns>The error.</returns>
	public static Error Stale(string detail) => new(StaleCode, detail);

	/// <summary>
	/// Creates the error of a bounding box that cannot be used.
	/// </summary>
	/// <param name="reason">Why the box is refused; it never repeats the box.</param>
	/// <returns>The error.</returns>
	public static Error BoundingBoxInvalid(string reason) => new(BoundingBoxInvalidCode, reason);
	#endregion
}
