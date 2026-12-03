using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.FinishRefreshRun;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to finish a refresh run once every source of its job was tried: the run succeeds when each required source was
///              published or verified unchanged, and fails otherwise. The answer says how it ended.
/// </summary>
/// <param name="RunId">The identifier of the run.</param>
public sealed record FinishRefreshRunCommand(Guid RunId) : ICommand<FinishedRun>;
