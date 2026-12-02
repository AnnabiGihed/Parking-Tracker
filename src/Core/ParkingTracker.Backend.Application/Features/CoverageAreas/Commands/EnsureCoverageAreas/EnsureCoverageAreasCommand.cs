using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.CoverageAreas.Commands.EnsureCoverageAreas;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to make sure that the coverage areas of the seeds exist with a schedule for each of their jobs. The jobs host
///              sends it at every start-up. It creates what is missing and never changes or deletes what exists; the answer is the
///              number of areas it created.
/// </summary>
/// <param name="Seeds">The areas that must exist, with their default schedules.</param>
public sealed record EnsureCoverageAreasCommand(IReadOnlyList<CoverageAreaSeed> Seeds) : ICommand<int>;
