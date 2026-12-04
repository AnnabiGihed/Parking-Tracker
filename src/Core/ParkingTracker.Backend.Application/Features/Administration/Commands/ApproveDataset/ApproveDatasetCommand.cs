using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.Administration.Commands.ApproveDataset;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to approve a snapshot the publication guard refused, so that its area publishes it. Only a rejected snapshot can
///              be approved.
/// </summary>
/// <param name="SnapshotId">The identifier of the snapshot.</param>
public sealed record ApproveDatasetCommand(Guid SnapshotId) : ICommand;
