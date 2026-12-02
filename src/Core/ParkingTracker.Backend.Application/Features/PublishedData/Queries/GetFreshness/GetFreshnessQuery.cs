using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetFreshness;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the freshness of every source of every coverage area (architecture 5.5). Unlike a data query it answers when
///              the data is not fresh: it is the report of what is.
/// </summary>
public sealed record GetFreshnessQuery : IQuery<IReadOnlyList<FreshnessEntry>>;
