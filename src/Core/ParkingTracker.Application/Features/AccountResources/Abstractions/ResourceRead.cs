namespace ParkingTracker.Application.Features.AccountResources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The answer of a read of an account resource: the outcome, the revision of the strong entity tag, and the document when it was sent.
/// </summary>
/// <typeparam name="TDocument">The document of the resource.</typeparam>
/// <param name="Outcome">What the server answered.</param>
/// <param name="Revision">The revision of the resource; 0 when there is none.</param>
/// <param name="Document">The document; <see langword="null"/> unless the outcome is <see cref="ResourceReadOutcome.Found"/>.</param>
public sealed record ResourceRead<TDocument>(ResourceReadOutcome Outcome, long Revision, TDocument? Document)
	where TDocument : class
{
}
