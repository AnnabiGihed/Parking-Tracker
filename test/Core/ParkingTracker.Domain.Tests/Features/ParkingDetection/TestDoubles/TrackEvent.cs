using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects.Motion;

namespace ParkingTracker.Domain.Tests.Features.ParkingDetection.TestDoubles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : One thing that reached the detector: a fix or an activity transition, with the moment it arrived.
/// </summary>
/// <param name="Arrival">When it reached the detector.</param>
/// <param name="Fix">The fix, or <see langword="null"/> for a transition.</param>
/// <param name="Transition">The transition, or <see langword="null"/> for a fix.</param>
public sealed record TrackEvent(DateTimeOffset Arrival, GpsFix? Fix, MotionTransition? Transition);
