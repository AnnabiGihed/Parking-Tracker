using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.Administration.Commands.DiscardDataset;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to discard a snapshot the publication guard refused: the snapshot is deleted and its rows go with it. Only a
///              rejected snapshot can be discarded.
/// </summary>
/// <param name="SnapshotId">The identifier of the snapshot.</param>
public sealed record DiscardDatasetCommand(Guid SnapshotId) : ICommand;
