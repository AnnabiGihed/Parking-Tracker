using ParkingTracker.Backend.Application.Features.Administration.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.Administration.Queries.GetRefreshRun;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for one refresh run with the step of each source it fetched.
/// </summary>
/// <param name="RunId">The identifier of the run.</param>
public sealed record GetRefreshRunQuery(Guid RunId) : IQuery<RunDetail>;
