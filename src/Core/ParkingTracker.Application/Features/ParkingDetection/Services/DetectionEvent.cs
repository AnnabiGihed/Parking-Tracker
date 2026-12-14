namespace ParkingTracker.Application.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One line of the detection diagnostics buffer. It holds codes and a rounded distance only: no position, no speed and no
///              accuracy, so that nothing in the buffer tells where the user was (ADR-0046, R9).
/// </summary>
/// <param name="Time">When the event happened.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Subject">The code of what the event is about, such as an activity, a state or an outcome name.</param>
/// <param name="Detail">A second code, or <see langword="null"/> when the kind has none.</param>
/// <param name="Metres">A distance rounded to 10 metres, or <see langword="null"/> when the kind has none.</param>
public sealed record DetectionEvent(DateTimeOffset Time, DetectionEventKind Kind, string Subject, string? Detail, int? Metres);
