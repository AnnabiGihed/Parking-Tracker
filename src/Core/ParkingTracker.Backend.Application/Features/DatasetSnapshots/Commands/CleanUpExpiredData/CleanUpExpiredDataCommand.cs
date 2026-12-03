using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Commands.CleanUpExpiredData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to delete the snapshots and runs that are past their retention (architecture 5.6): superseded snapshots 7 days
///              after their replacement, rejected ones after 30 days, staged ones left by a run that stopped after 1 day, and runs
///              after 400 days. The answer says how much was deleted.
/// </summary>
public sealed record CleanUpExpiredDataCommand : ICommand<CleanupCounts>;
