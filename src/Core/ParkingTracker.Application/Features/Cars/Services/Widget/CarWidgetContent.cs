namespace ParkingTracker.Application.Features.Cars.Services.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the home screen widget says about the parked car, before it is written in words (ADR-0057).
/// </summary>
/// <param name="State">Which of the closed set of states it is.</param>
/// <param name="Street">The street without a house number; empty when unknown or not clearly a street.</param>
/// <param name="Status">What applies there; used for <see cref="CarWidgetState.Parked"/> only.</param>
/// <param name="TimeKind">Which time line is shown.</param>
/// <param name="TimeAt">The moment of the time line, or <see langword="null"/> without one.</param>
/// <param name="NextChange">The next moment the answer can change, so that the host can draw again, or <see langword="null"/> when none is known.</param>
public sealed record CarWidgetContent(
	CarWidgetState State,
	string Street = "",
	CarWidgetStatus Status = CarWidgetStatus.Free,
	CarWidgetTimeKind TimeKind = CarWidgetTimeKind.None,
	DateTimeOffset? TimeAt = null,
	DateTimeOffset? NextChange = null);
