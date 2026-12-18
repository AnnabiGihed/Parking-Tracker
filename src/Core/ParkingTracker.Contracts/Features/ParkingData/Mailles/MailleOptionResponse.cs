namespace ParkingTracker.Contracts.Features.ParkingData.Mailles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One maille option of the card form.
/// </summary>
/// <param name="ZoneCode">The zone code.</param>
/// <param name="NameFrench">The name in French, or <see langword="null"/>.</param>
public sealed record MailleOptionResponse(string ZoneCode, string? NameFrench);
