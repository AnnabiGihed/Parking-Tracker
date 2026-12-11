namespace ParkingTracker.Contracts.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The answer of a write of an account resource: the revision it is stored under, which is also the entity tag.
/// </summary>
/// <param name="Revision">The revision of the stored resource, 1 for the first write.</param>
public sealed record ResourceRevisionResponse(long Revision);
