using ParkingTracker.Backend.Application.Features.Availability.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;

namespace ParkingTracker.Backend.Application.Features.Availability.Commands.RebuildSegments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks to rebuild the street segments of spot availability from the published zone surfaces (ADR-0045 section 1): blocks of
///              about 100 to 200 m under stable keys, the keys no longer produced retired for 30 days. It is safe to run again at any time.
///              Without an area it rebuilds every area (the daily safety net); with one it rebuilds that area only, which a publication of
///              its zones asks for, and retires nothing in another area.
/// </summary>
/// <param name="AreaCode">The code of the one area to rebuild, or <see langword="null"/> for every area.</param>
public sealed record RebuildAvailabilitySegmentsCommand(string? AreaCode = null) : ICommand<SegmentRebuildCounts>;
