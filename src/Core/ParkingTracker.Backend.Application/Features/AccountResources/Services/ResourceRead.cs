namespace ParkingTracker.Backend.Application.Features.AccountResources.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : An account resource as it is stored: the decrypted document and the revision it is stored under, which the API sends as
///              the entity tag.
/// </summary>
/// <typeparam name="TDocument">The type of the document.</typeparam>
/// <param name="Document">The decrypted document.</param>
/// <param name="Revision">The revision of the stored resource.</param>
public sealed record ResourceRead<TDocument>(TDocument Document, long Revision);
