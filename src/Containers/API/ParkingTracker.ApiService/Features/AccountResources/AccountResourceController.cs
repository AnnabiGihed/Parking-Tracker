using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.Accounts.Errors;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Contracts.Features.AccountResources;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Authentication.Models;
using Pivot.Framework.Containers.API.Abstractions;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ApiService.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the controllers of the account resources share (ADR-0043): the signed-in user, the reading of the precondition headers
///              and the answers that Pivot maps no status for. The revision is the strong <c>ETag</c>; a write names what it is based on
///              with <c>If-Match</c> (the revision) or <c>If-None-Match: *</c> (create), so a phone never overwrites what it has not seen. A
///              missing precondition is 428 and a malformed or contradictory one is 400, a stale revision is 412, and a stored resource
///              that cannot be read is a 500 without a cause, all as problem documents like the other answers.
/// </summary>
public abstract class AccountResourceController : ApiController
{
	#region Constants
	/// <summary>
	/// The most bytes the body of a write may have: the 32 KB a document may have in plain text, with room for the JSON escapes of the
	/// request and no more.
	/// </summary>
	public const int MaximumBodyBytes = 40960;

	/// <summary>
	/// The error code and problem type of a write without a precondition header.
	/// </summary>
	public const string PreconditionRequiredType = "AccountResource.PreconditionRequired";

	/// <summary>
	/// The error code and problem type of a malformed or contradictory precondition header.
	/// </summary>
	public const string PreconditionInvalidType = "AccountResource.PreconditionInvalid";

	/// <summary>
	/// The value of <c>If-None-Match</c> that asks to create.
	/// </summary>
	private const string CreateOnlyValue = "*";

	/// <summary>
	/// The prefix of a weak entity tag.
	/// </summary>
	private const string WeakPrefix = "W/";
	#endregion

	#region Fields
	/// <summary>
	/// The signed-in user of the request.
	/// </summary>
	private readonly ICurrentUser currentUser;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountResourceController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries and commands to their handlers.</param>
	/// <param name="currentUser">The signed-in user of the request.</param>
	protected AccountResourceController(ISender sender, ICurrentUser currentUser)
		: base(sender)
	{
		this.currentUser = currentUser;
	}
	#endregion

	#region Protected Methods
	/// <summary>
	/// Reads the account of the request.
	/// </summary>
	/// <param name="accountId">The identifier from the subject of the access token.</param>
	/// <returns><see langword="true"/> when the token names an account.</returns>
	protected bool TryGetAccount(out Guid accountId)
	{
		accountId = currentUser.UserId ?? Guid.Empty;
		return currentUser.UserId is not null;
	}

	/// <summary>
	/// Answers a read of a resource: the document with its entity tag, or 304 when the caller has that revision.
	/// </summary>
	/// <typeparam name="TDocument">The type of the document.</typeparam>
	/// <param name="result">The result of the query.</param>
	/// <returns>200 with the document, 304, or the failure.</returns>
	protected IActionResult AnswerRead<TDocument>(Result<ResourceRead<TDocument>> result)
	{
		if (result.IsFailure)
		{
			return AnswerFailure(result);
		}

		Response.Headers.ETag = FormatEntityTag(result.Value.Revision);
		Response.Headers.CacheControl = "private, no-cache";
		return MatchesAny(Request.Headers.IfNoneMatch.ToString(), result.Value.Revision)
			? StatusCode(StatusCodes.Status304NotModified)
			: Ok(result.Value.Document);
	}

	/// <summary>
	/// Sets the entity tag of the answer to a revision.
	/// </summary>
	/// <param name="revision">The revision after the write.</param>
	protected void SetEntityTag(long revision)
	{
		Response.Headers.ETag = FormatEntityTag(revision);
	}

	/// <summary>
	/// Answers a write that succeeded with the new revision in the body and in the entity tag.
	/// </summary>
	/// <param name="revision">The revision after the write.</param>
	/// <returns>200 with the revision.</returns>
	protected IActionResult AnswerRevision(long revision)
	{
		SetEntityTag(revision);
		return Ok(new ResourceRevisionResponse(revision));
	}

	/// <summary>
	/// Reads what a write that creates or replaces is based on: <c>If-None-Match: *</c> to create, or <c>If-Match</c> with a revision of 1 or more.
	/// </summary>
	/// <param name="condition">The condition; <see langword="null"/> when the answer is a refusal.</param>
	/// <returns>The answer to send when the headers are missing (428) or malformed (400); <see langword="null"/> when the condition was read.</returns>
	protected ObjectResult? ReadCreateOrReplace(out ResourceWriteCondition? condition)
	{
		condition = null;
		var ifMatch = Request.Headers.IfMatch;
		var ifNoneMatch = Request.Headers.IfNoneMatch;
		if (ifMatch.Count == 0 && ifNoneMatch.Count == 0)
		{
			return Refuse(StatusCodes.Status428PreconditionRequired, "Precondition Required", PreconditionRequiredType, "Send If-Match with the revision, or If-None-Match: * to create."); // not-user-text: placeholder that the problem texts filter replaces from the resources
		}

		if (ifMatch.Count > 0 && ifNoneMatch.Count > 0)
		{
			return BadPrecondition();
		}

		if (ifNoneMatch.Count > 0)
		{
			if (ifNoneMatch.Count == 1 && string.Equals(ifNoneMatch[0], CreateOnlyValue, StringComparison.Ordinal))
			{
				condition = ResourceWriteCondition.CreateOnly;
				return null;
			}

			return BadPrecondition();
		}

		if (ifMatch.Count == 1 && TryParseEntityTag(ifMatch[0], 1, out var revision))
		{
			condition = ResourceWriteCondition.ForRevision(revision);
			return null;
		}

		return BadPrecondition();
	}

	/// <summary>
	/// Reads the revision a write or a delete is based on from <c>If-Match</c>, which is required.
	/// </summary>
	/// <param name="minimum">The lowest revision the route accepts: 0 for the places of an account without a row, 1 otherwise.</param>
	/// <param name="revision">The revision; 0 when the answer is a refusal.</param>
	/// <returns>The answer to send when the header is missing (428) or malformed (400); <see langword="null"/> when the revision was read.</returns>
	protected ObjectResult? ReadRequiredRevision(long minimum, out long revision)
	{
		revision = 0;
		var ifMatch = Request.Headers.IfMatch;
		if (ifMatch.Count == 0 && Request.Headers.IfNoneMatch.Count == 0)
		{
			return Refuse(StatusCodes.Status428PreconditionRequired, "Precondition Required", PreconditionRequiredType, "Send If-Match with the revision."); // not-user-text: placeholder that the problem texts filter replaces from the resources
		}

		return ifMatch.Count == 1 && Request.Headers.IfNoneMatch.Count == 0 && TryParseEntityTag(ifMatch[0], minimum, out revision)
			? null
			: BadPrecondition();
	}

	/// <summary>
	/// Answers a failed result: 412 for a failed precondition, 500 without a cause for a resource that cannot be read, the usual mapping otherwise.
	/// </summary>
	/// <param name="result">The failed result.</param>
	/// <returns>The answer.</returns>
	protected ActionResult AnswerFailure(Result result)
	{
		var code = result.Error.Code;
		if (string.Equals(code, AccountResourceErrors.PreconditionFailed.Code, StringComparison.Ordinal))
		{
			return Refuse(StatusCodes.Status412PreconditionFailed, "Precondition Failed", code, "Read the resource again before writing."); // not-user-text: placeholder that the problem texts filter replaces from the resources
		}

		if (IsUnreadable(code))
		{
			// One answer for every cause, also for the profile that the split or the vehicle reads: the cause is in the log, and the key being unknown must not be told to a client.
			return Refuse(StatusCodes.Status500InternalServerError, "Internal Server Error", AccountResourceErrors.Unreadable.Code, null); // not-user-text: placeholder that the problem texts filter replaces from the resources
		}

		return HandleFailure(result);
	}

	/// <summary>
	/// Builds a problem answer.
	/// </summary>
	/// <param name="status">The status code.</param>
	/// <param name="title">The title.</param>
	/// <param name="type">The error code, as the other problems carry it.</param>
	/// <param name="detail">What to do, without private data; <see langword="null"/> for none.</param>
	/// <returns>The answer.</returns>
	protected ObjectResult Refuse(int status, string title, string type, string? detail)
	{
		return StatusCode(status, new ProblemDetails { Status = status, Title = title, Type = type, Detail = detail });
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether an error code says that something stored cannot be read: a resource, or the profile that is split or holds the vehicle.
	/// </summary>
	/// <param name="code">The error code.</param>
	/// <returns><see langword="true"/> for an unreadable resource or profile, or a key that is not configured.</returns>
	private static bool IsUnreadable(string code)
	{
		return string.Equals(code, AccountResourceErrors.Unreadable.Code, StringComparison.Ordinal)
			|| string.Equals(code, ProfileErrors.Unreadable.Code, StringComparison.Ordinal)
			|| string.Equals(code, ProfileErrors.KeyUnknown.Code, StringComparison.Ordinal);
	}

	/// <summary>
	/// Answers 400 for a precondition header that is malformed or contradicts the other.
	/// </summary>
	/// <returns>The answer.</returns>
	private ObjectResult BadPrecondition()
	{
		return Refuse(StatusCodes.Status400BadRequest, "Bad Request", PreconditionInvalidType, "Send either If-Match with one revision in quotes, or If-None-Match: *."); // not-user-text: placeholder that the problem texts filter replaces from the resources
	}

	/// <summary>
	/// Writes a revision as a strong entity tag.
	/// </summary>
	/// <param name="revision">The revision.</param>
	/// <returns>The revision in quotes.</returns>
	private static string FormatEntityTag(long revision)
	{
		return $"\"{revision.ToString(CultureInfo.InvariantCulture)}\"";
	}

	/// <summary>
	/// Reads a strong entity tag that holds a revision.
	/// </summary>
	/// <param name="value">The header value.</param>
	/// <param name="minimum">The lowest revision accepted.</param>
	/// <param name="revision">The revision.</param>
	/// <returns><see langword="true"/> when the value is a revision of at least the minimum in quotes, written without leading zeros or signs.</returns>
	private static bool TryParseEntityTag(string? value, long minimum, out long revision)
	{
		revision = 0;
		if (value is not { Length: >= 3 } || value[0] != '"' || value[^1] != '"')
		{
			return false;
		}

		var digits = value[1..^1];
		return long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out revision)
			&& revision >= minimum
			&& string.Equals(digits, revision.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
	}

	/// <summary>
	/// Tells whether an If-None-Match header names the current revision, with the weak comparison that GET uses.
	/// </summary>
	/// <param name="header">The header value; empty for none.</param>
	/// <param name="revision">The current revision.</param>
	/// <returns><see langword="true"/> when one of the listed tags is the current one, or the list is <c>*</c>.</returns>
	private static bool MatchesAny(string header, long revision)
	{
		var current = FormatEntityTag(revision);
		foreach (var part in header.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
		{
			var tag = part.StartsWith(WeakPrefix, StringComparison.Ordinal) ? part[WeakPrefix.Length..] : part;
			if (string.Equals(tag, CreateOnlyValue, StringComparison.Ordinal) || string.Equals(tag, current, StringComparison.Ordinal))
			{
				return true;
			}
		}

		return false;
	}
	#endregion
}
