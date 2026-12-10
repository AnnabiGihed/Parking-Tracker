using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetMailleOptions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the maille options of one municipality for the card form (architecture 5.5): one option per zone code of
///              its published mailles.
/// </summary>
/// <param name="Municipality">The code of the municipality's coverage area, for example <c>ixelles</c>.</param>
public sealed record GetMailleOptionsQuery(string? Municipality) : IQuery<DataAnswer<MailleOption>>;
