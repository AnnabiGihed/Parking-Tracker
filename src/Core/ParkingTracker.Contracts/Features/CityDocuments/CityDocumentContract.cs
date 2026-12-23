namespace ParkingTracker.Contracts.Features.CityDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the server and the phone share about the delivery of one City document, <c>PUT /api/v1/city-documents</c>
///              (ADR-0053): the route, the media type, the names of the headers and the size limit.
/// </summary>
public static class CityDocumentContract
{
	#region Constants
	/// <summary>
	/// The last segment of the route.
	/// </summary>
	public const string Segment = "city-documents"; // not-user-text: route of our API, never shown

	/// <summary>
	/// The route, relative to the address of the API.
	/// </summary>
	public const string Route = "api/v1/" + Segment; // not-user-text: route of our API, never shown

	/// <summary>
	/// The query parameter that holds the address of the document.
	/// </summary>
	public const string UrlParameter = "url";

	/// <summary>
	/// The media type of a document.
	/// </summary>
	public const string MediaType = "application/pdf";

	/// <summary>
	/// The request header that holds the <c>ETag</c> the City sent the phone.
	/// </summary>
	public const string ETagHeader = "X-City-ETag"; // not-user-text: name of an HTTP header, never shown

	/// <summary>
	/// The request header that holds the <c>Last-Modified</c> the City sent the phone.
	/// </summary>
	public const string LastModifiedHeader = "X-City-Last-Modified"; // not-user-text: name of an HTTP header, never shown

	/// <summary>
	/// The largest document, 2 MiB; the largest document of the City is about a tenth of it.
	/// </summary>
	public const int MaximumDocumentBytes = 2 * 1024 * 1024;
	#endregion
}
