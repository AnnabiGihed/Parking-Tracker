using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.RefreshRuns.Commands.AbandonRefreshRun;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to mark one refresh run as abandoned when it is still running. The refresh pipeline sends it when it could not
///              finish a run, so that the run does not block its job until the next start of the host. The answer is
///              <see langword="true"/> when the run was abandoned and <see langword="false"/> when it had already ended.
/// </summary>
/// <param name="RunId">The identifier of the run.</param>
public sealed record AbandonRefreshRunCommand(Guid RunId) : ICommand<bool>;
