using ParkingTracker.Contracts.Features.AccountResources;

namespace ParkingTracker.Application.Features.AccountResources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port of the residents' card on the server: <c>/api/v1/me/card</c> (ADR-0043).
/// </summary>
public interface ICardClient : IRevisionedResourceClient<CardDocument>
{
}
