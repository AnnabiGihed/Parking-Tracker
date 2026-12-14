using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Commands.PublishDataset;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to download one source for a running refresh run and publish it (architecture 5.6). The download streams the
///              rows into a new snapshot inside the publication transaction; the answer says what happened to the source. A seed
///              (ADR-0043) publishes without a run: no step is recorded.
/// </summary>
/// <param name="RunId">The identifier of the running run, or <see langword="null"/> for a seed that no run records.</param>
/// <param name="AreaCode">The code of the area the run refreshes.</param>
/// <param name="Download">The download of the source, which the host builds.</param>
public sealed record PublishDatasetCommand(Guid? RunId, string AreaCode, IDatasetDownload Download) : ICommand<PublishedStep>;
