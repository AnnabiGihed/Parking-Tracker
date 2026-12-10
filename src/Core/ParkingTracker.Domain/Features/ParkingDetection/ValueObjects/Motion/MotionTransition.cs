namespace ParkingTracker.Domain.Features.ParkingDetection.ValueObjects.Motion;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : One change of the phone's physical activity: the user entered or left an activity. It carries the moment the change
///              happened, which can be well before it was reported, because the platform delivers transitions late and in batches.
/// </summary>
/// <param name="Activity">The activity that was entered or left.</param>
/// <param name="Entered"><see langword="true"/> when the activity started, <see langword="false"/> when it ended.</param>
/// <param name="Time">When the change happened, on the same time base as the fixes.</param>
public sealed record MotionTransition(MotionActivity Activity, bool Entered, DateTimeOffset Time);
