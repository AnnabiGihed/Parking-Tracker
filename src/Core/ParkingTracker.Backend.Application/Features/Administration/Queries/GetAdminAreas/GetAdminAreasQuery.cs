using ParkingTracker.Backend.Application.Features.Administration.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.Administration.Queries.GetAdminAreas;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the admin overview of every coverage area: its jobs with their schedules and the freshness of each source.
/// </summary>
public sealed record GetAdminAreasQuery : IQuery<IReadOnlyList<AdminAreaView>>;
