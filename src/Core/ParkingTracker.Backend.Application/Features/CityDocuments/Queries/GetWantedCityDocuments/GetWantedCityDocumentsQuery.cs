using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.CityDocuments.Queries.GetWantedCityDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks which City documents the admin's phone should deliver (ADR-0053): none while the server reads the City's website
///              itself. Who may ask is decided by the caller.
/// </summary>
public sealed record GetWantedCityDocumentsQuery : IQuery<IReadOnlyList<string>>;
