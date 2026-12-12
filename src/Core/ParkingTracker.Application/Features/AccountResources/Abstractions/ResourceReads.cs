namespace ParkingTracker.Application.Features.AccountResources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Builds the answers of a read of an account resource (a non-generic home for the factories of <see cref="ResourceRead{TDocument}"/>).
/// </summary>
public static class ResourceReads
{
	#region Public Methods
	/// <summary>
	/// Builds the answer for a revision that is still current.
	/// </summary>
	/// <typeparam name="TDocument">The document of the resource.</typeparam>
	/// <returns>The answer.</returns>
	public static ResourceRead<TDocument> NotModified<TDocument>()
		where TDocument : class
	{
		return new ResourceRead<TDocument>(ResourceReadOutcome.NotModified, 0, null);
	}

	/// <summary>
	/// Builds the answer for an account without the resource.
	/// </summary>
	/// <typeparam name="TDocument">The document of the resource.</typeparam>
	/// <returns>The answer.</returns>
	public static ResourceRead<TDocument> NotFound<TDocument>()
		where TDocument : class
	{
		return new ResourceRead<TDocument>(ResourceReadOutcome.NotFound, 0, null);
	}

	/// <summary>
	/// Builds the answer for a document that the server sent.
	/// </summary>
	/// <typeparam name="TDocument">The document of the resource.</typeparam>
	/// <param name="revision">The revision of the entity tag.</param>
	/// <param name="document">The document.</param>
	/// <returns>The answer.</returns>
	public static ResourceRead<TDocument> Found<TDocument>(long revision, TDocument document)
		where TDocument : class
	{
		return new ResourceRead<TDocument>(ResourceReadOutcome.Found, revision, document);
	}
	#endregion
}
