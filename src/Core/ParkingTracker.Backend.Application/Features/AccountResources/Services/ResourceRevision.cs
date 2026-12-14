namespace ParkingTracker.Backend.Application.Features.AccountResources.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The result of a write of an account resource: the revision it is stored under.
/// </summary>
/// <param name="Revision">The revision of the stored resource, 1 for the first write.</param>
public sealed record ResourceRevision(long Revision);
