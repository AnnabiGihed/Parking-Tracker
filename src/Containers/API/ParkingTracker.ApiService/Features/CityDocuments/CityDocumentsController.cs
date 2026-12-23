using System.ComponentModel.DataAnnotations;
using System.Net.Http.Headers;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ParkingTracker.ApiService.Features.Authentication;
using ParkingTracker.ApiService.Features.RateLimiting;
using ParkingTracker.Backend.Application.Features.CityDocuments.Commands.StoreCityDocument;
using ParkingTracker.Contracts.Features.CityDocuments;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Containers.API.Abstractions;

namespace ParkingTracker.ApiService.Features.CityDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Receives the City documents the admin's phone delivers, one per request (ADR-0053). It needs a signed-in account on the
///              admin allow-list, checked on every request, and no admin role: a phone session never becomes an admin session
///              (ADR-0038). It stays outside <c>/api/v1/admin</c>, which the proxy closes to the internet. The server never fetches
///              the address it is given.
/// </summary>
[Route("api/v{version:apiVersion}/" + CityDocumentContract.Segment)]
[ApiVersion(1.0)]
[Authorize(Policy = AuthenticationExtensions.CityDocumentsCourierPolicyName)]
[EnableRateLimiting(RateLimitSettings.AccountPolicyName)]
[Tags("City documents")]
public sealed class CityDocumentsController : ApiController
{
	#region Constants
	/// <summary>
	/// The identifier of the operation in the OpenAPI document.
	/// </summary>
	public const string OperationId = "putCityDocument";
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CityDocumentsController"/> class.
	/// </summary>
	/// <param name="sender">Sends the command to its handler.</param>
	public CityDocumentsController(ISender sender)
		: base(sender)
	{
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Stores one document; the body is the PDF itself.
	/// </summary>
	/// <param name="url">The address of the document on the City's website.</param>
	/// <param name="etag">The <c>ETag</c> the City sent, when it sent one.</param>
	/// <param name="lastModified">The <c>Last-Modified</c> the City sent, when it sent one.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>204 when stored; 400, 401, 403, 413, 415 or 429 otherwise.</returns>
	[HttpPut]
	[RequestSizeLimit(CityDocumentContract.MaximumDocumentBytes)]
	[EndpointName(OperationId)]
	[EndpointSummary("Deliver one City document")]
	[EndpointDescription("Stores one official document of the City of Brussels that the phone of an account on the admin allow-list fetched, for 24 hours (ADR-0053). The body is the PDF, at most 2 MiB. The address must be one of those client-config lists in cityDocumentsWanted; the server never fetches it. Sending an address again replaces the document. The document that completes the delivery starts the rebuild of the City sectors. Limited per account: 120 requests per minute with a burst of 30.")]
	[ProducesResponseType(StatusCodes.Status204NoContent)]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> Put(
		[FromQuery(Name = CityDocumentContract.UrlParameter), Required] string url,
		[FromHeader(Name = CityDocumentContract.ETagHeader)] string? etag,
		[FromHeader(Name = CityDocumentContract.LastModifiedHeader)] string? lastModified,
		CancellationToken cancellationToken)
	{
		// Checked here: [Consumes] answers 404 instead of 415 on a versioned route.
		if (!MediaTypeHeaderValue.TryParse(Request.ContentType, out var mediaType) || !string.Equals(mediaType.MediaType, CityDocumentContract.MediaType, StringComparison.OrdinalIgnoreCase))
		{
			return Problem(statusCode: StatusCodes.Status415UnsupportedMediaType);
		}

		var content = await ReadBodyAsync(cancellationToken).ConfigureAwait(false);
		if (content is null)
		{
			return Problem(statusCode: StatusCodes.Status413PayloadTooLarge);
		}

		var result = await Sender.Send(new StoreCityDocumentCommand(url, content, etag, lastModified), cancellationToken).ConfigureAwait(false);
		return result.IsFailure ? HandleFailure(result) : NoContent();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the body up to the largest document, so a body of unknown length is bounded too.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The bytes, or <see langword="null"/> when the body is larger than a document may be.</returns>
	private async Task<byte[]?> ReadBodyAsync(CancellationToken cancellationToken)
	{
		if (Request.ContentLength > CityDocumentContract.MaximumDocumentBytes)
		{
			return null;
		}

		using var buffer = new MemoryStream();
		var chunk = new byte[81_920];
		int read;
		while ((read = await Request.Body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
		{
			if (buffer.Length + read > CityDocumentContract.MaximumDocumentBytes)
			{
				return null;
			}

			await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
		}

		return buffer.ToArray();
	}
	#endregion
}
