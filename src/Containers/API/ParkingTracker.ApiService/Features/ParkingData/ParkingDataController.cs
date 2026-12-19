using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;
using ParkingTracker.ApiService.Features.RateLimiting;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Containers.API.Abstractions;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ApiService.Features.ParkingData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the read-only data endpoints share (architecture 5.5): the route prefix, the sign-in they need (the fallback
///              policy of the host, so an anonymous caller gets 401), the <c>data</c> rate limit per account, and the answer. A fresh
///              answer carries its strong <c>ETag</c> and <c>Cache-Control: private, max-age=300</c>, and a matching
///              <c>If-None-Match</c> gives 304 without a body. A box with more rows than the cap of its source is 413 with the problem type
///              <c>box-too-large</c>. Data that is not fresh is 503 with the problem type <c>parking-data-stale</c>, never cached, and is decided before the ETag is compared, so a stale answer is never a 304.
/// </summary>
[Route("api/v{version:apiVersion}")]
[Asp.Versioning.ApiVersion(1.0)]
[EnableRateLimiting(RateLimitSettings.DataPolicyName)]
public abstract class ParkingDataController : ApiController
{
	#region Constants
	/// <summary>
	/// The cache header of a data answer: the phone may reuse it for five minutes.
	/// </summary>
	private const string DataCacheControl = "private, max-age=300";

	/// <summary>
	/// The prefix of a weak entity tag.
	/// </summary>
	private const string WeakPrefix = "W/";

	/// <summary>
	/// The value of <c>If-None-Match</c> that matches any current representation.
	/// </summary>
	private const string AnyValue = "*";
	#endregion

	#region Properties
	/// <summary>
	/// Gets the <c>Cache-Control</c> value of a successful answer: the data caches shortly by default; a controller whose data is
	/// revalidated on every use overrides it.
	/// </summary>
	protected virtual string CacheControl => DataCacheControl;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ParkingDataController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries to their handlers.</param>
	protected ParkingDataController(ISender sender)
		: base(sender)
	{
	}
	#endregion

	#region Protected Methods
	/// <summary>
	/// Answers the result of a data query.
	/// </summary>
	/// <typeparam name="TRow">The type of the rows.</typeparam>
	/// <typeparam name="TResponse">The transport record of the answer.</typeparam>
	/// <param name="result">The result of the query.</param>
	/// <param name="map">Builds the transport record from the answer.</param>
	/// <returns>503 for data that is not fresh, 413 for a box with too many rows, the usual mapping for any other failure, 304 for a matching tag, otherwise 200.</returns>
	protected IActionResult Answer<TRow, TResponse>(Result<DataAnswer<TRow>> result, Func<DataAnswer<TRow>, TResponse> map)
	{
		ArgumentNullException.ThrowIfNull(result);
		ArgumentNullException.ThrowIfNull(map);
		if (result.IsFailure)
		{
			return FailureOf(result);
		}

		var answer = result.Value;
		var entityTag = WithLanguage(answer.EntityTag);
		Response.Headers.ETag = entityTag;
		Response.Headers.CacheControl = CacheControl;
		Response.Headers.Append(HeaderNames.Vary, HeaderNames.AcceptLanguage);
		return MatchesAny(Request.Headers.IfNoneMatch.ToString(), entityTag)
			? StatusCode(StatusCodes.Status304NotModified)
			: Ok(map(answer));
	}
	#endregion

	#region Internal Methods
	/// <summary>
	/// Tells whether an If-None-Match header names the current tag, with the weak comparison that GET uses. The availability route shares it.
	/// </summary>
	/// <param name="header">The header value; empty for none.</param>
	/// <param name="entityTag">The current tag, quotes included.</param>
	/// <returns><see langword="true"/> when one of the listed tags is the current one, or the list is <c>*</c>.</returns>
	internal static bool MatchesAny(string header, string entityTag)
	{
		foreach (var part in header.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
		{
			var tag = part.StartsWith(WeakPrefix, StringComparison.Ordinal) ? part[WeakPrefix.Length..] : part;
			if (string.Equals(tag, AnyValue, StringComparison.Ordinal) || string.Equals(tag, entityTag, StringComparison.Ordinal))
			{
				return true;
			}
		}

		return false;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Maps a failed query: 503 for data that is not fresh, 413 for a box with too many rows, the usual mapping for the rest.
	/// </summary>
	/// <typeparam name="TRow">The type of the rows.</typeparam>
	/// <param name="result">The failed result.</param>
	/// <returns>The problem answer.</returns>
	private IActionResult FailureOf<TRow>(Result<DataAnswer<TRow>> result)
	{
		if (string.Equals(result.Error.Code, PublishedDataErrors.StaleCode, StringComparison.Ordinal))
		{
			return Problem(result.Error, StatusCodes.Status503ServiceUnavailable, "Parking data is out of date"); // not-user-text: placeholder that the problem texts filter replaces from the resources
		}

		return string.Equals(result.Error.Code, PublishedDataErrors.BoxTooLargeCode, StringComparison.Ordinal)
			? Problem(result.Error, StatusCodes.Status413PayloadTooLarge, "Too many rows in the box") // not-user-text: placeholder that the problem texts filter replaces from the resources
			: HandleFailure(result);
	}

	/// <summary>
	/// Answers a refusal that is never cached, with the error code as the problem type.
	/// </summary>
	/// <param name="error">The error, which holds no private data and does not repeat the box.</param>
	/// <param name="status">The HTTP status.</param>
	/// <param name="title">The short title.</param>
	/// <returns>The problem answer.</returns>
	private ObjectResult Problem(Error error, int status, string title)
	{
		Response.Headers.CacheControl = "no-store";
		return StatusCode(
			status,
			new ProblemDetails
			{
				Status = status,
				Title = title,
				Type = error.Code,
				Detail = error.Message,
			});
	}

	/// <summary>
	/// Adds the language of the request to a tag, because some titles of the answer are written in it: a 304 must never serve the text of one language to another.
	/// </summary>
	/// <param name="entityTag">The tag of the data, quotes included.</param>
	/// <returns>The tag with the two-letter language before the closing quote.</returns>
	private static string WithLanguage(string entityTag)
	{
		return $"{entityTag.TrimEnd('"')}-{CultureInfo.CurrentUICulture.TwoLetterISOLanguageName}\"";
	}
	#endregion
}
