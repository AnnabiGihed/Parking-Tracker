namespace ParkingTracker.Contracts.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The parked car of the account (ADR-0043): where and when it was parked, the place label, the decision as codes and the running timer. An account has at most one; ending it deletes it.
/// </summary>
/// <param name="ParkedAt">When the position was saved.</param>
/// <param name="Latitude">The latitude in degrees.</param>
/// <param name="Longitude">The longitude in degrees.</param>
/// <param name="AccuracyMeters">The accuracy of the fix in metres, or <see langword="null"/> when unknown.</param>
/// <param name="PlaceLabel">Where the car is in words, or <see langword="null"/>.</param>
/// <param name="Decision">What the app said then, as codes, or <see langword="null"/> when no decision was taken.</param>
/// <param name="Timer">The running timer, or <see langword="null"/> when there is none.</param>
/// <param name="SpaceConfirmed">Whether the driver confirmed that the position is the marked space the car stands in (ADR-0054). <see langword="false"/> for a position from the phone's location alone, and when an older app omits it; only a confirmed space can be shown to others.</param>
/// <param name="PlaceKind"><c>CarParkGuessed</c> when the app thinks that the car is in a car park, <c>CarParkConfirmed</c> when the driver said so (ADR-0055), or <see langword="null"/> on the street and when an older app omits it. Never together with <paramref name="SpaceConfirmed"/>.</param>
public sealed record ParkingSessionDocument(DateTimeOffset ParkedAt, double Latitude, double Longitude, double? AccuracyMeters, string? PlaceLabel, DecisionCodeDocument? Decision, TimerDocument? Timer, bool SpaceConfirmed = false, string? PlaceKind = null);
