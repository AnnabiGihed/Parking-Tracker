namespace ParkingTracker.Contracts.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The open problems of the data pipeline.
/// </summary>
/// <param name="Alerts">The alerts, ordered by kind and area; empty when nothing is wrong.</param>
public sealed record AdminAlertsResponse(IReadOnlyList<AdminAlertResponse> Alerts);
