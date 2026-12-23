using ParkingTracker.Backend.Application.Features.Administration.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.Administration.Queries.GetAlerts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the open problems of the data pipeline: the sources that are not fresh, the latest failed run of
///              each area and job in the last 45 days
///              that no later run made good, and the rejected snapshots that wait for an admin.
/// </summary>
public sealed record GetAlertsQuery : IQuery<IReadOnlyList<AdminAlert>>;
