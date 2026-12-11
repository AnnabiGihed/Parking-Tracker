using ParkingTracker.Contracts.Features.Accounts;

namespace ParkingTracker.Backend.Application.Features.Accounts.Queries.GetPreferences;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The preferences of an account as they are stored (ADR-0043, ADR-0044); a preference that was never chosen is
///              <see langword="null"/>.
/// </summary>
/// <param name="Language">The two-letter code of the stored language, or <see langword="null"/>.</param>
/// <param name="Appearance">The name of the stored colour scheme, or <see langword="null"/>.</param>
/// <param name="NavigationApp">The name of the stored navigation app, or <see langword="null"/>.</param>
/// <param name="MapLayers">The stored map layers, or <see langword="null"/>.</param>
public sealed record GetPreferencesResponse(string? Language, string? Appearance = null, string? NavigationApp = null, MapLayersDocument? MapLayers = null);
