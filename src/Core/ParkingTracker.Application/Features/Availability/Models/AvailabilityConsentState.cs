namespace ParkingTracker.Application.Features.Availability.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The consent of the account to share when it parks and leaves, as the server holds it.
/// </summary>
/// <param name="IsOn">Whether the account consents now; <see langword="false"/> for a server that does not know the field.</param>
/// <param name="NoticeVersion">The version of the notice the account last accepted, or <see langword="null"/> when it never did.</param>
public sealed record AvailabilityConsentState(bool IsOn, string? NoticeVersion);
