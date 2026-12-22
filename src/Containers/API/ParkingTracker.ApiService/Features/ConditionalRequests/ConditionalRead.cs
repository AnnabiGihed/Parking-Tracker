using Microsoft.Net.Http.Headers;
using Pivot.Framework.Containers.API.ConditionalRequests;

namespace ParkingTracker.ApiService.Features.ConditionalRequests;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Decides, for every read that carries an entity tag, whether the caller already has the current representation, with
///              Pivot's evaluator. Only that answer is used: a read of this API is documented with 304 and never with 412 or a 400 for
///              its headers, so a malformed <c>If-None-Match</c> or an <c>If-Match</c> that does not match gets the full answer.
/// </summary>
internal static class ConditionalRead
{
	#region Internal Methods
	/// <summary>
	/// Tells whether <c>If-None-Match</c> names the current representation: strong or weak, in a list, or as <c>*</c>.
	/// </summary>
	/// <param name="request">The GET request.</param>
	/// <param name="entityTag">The current entity tag, quotes included.</param>
	/// <returns><see langword="true"/> when the answer is 304.</returns>
	internal static bool IsNotModified(this HttpRequest request, string entityTag)
	{
		var current = new RepresentationValidators(EntityTagHeaderValue.Parse(entityTag));
		return ConditionalRequestEvaluator.Evaluate(request, current) == ConditionalRequestOutcome.NotModified;
	}
	#endregion
}
