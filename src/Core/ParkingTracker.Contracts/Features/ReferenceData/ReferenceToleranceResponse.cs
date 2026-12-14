namespace ParkingTracker.Contracts.Features.ReferenceData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One tolerance agreement a sector carries with a neighbouring municipality, with the street rows it covers.
/// </summary>
/// <param name="Code">The code of the agreement, for example <c>LIM_AUD_WABO</c>.</param>
/// <param name="Label">The display label of the agreement.</param>
/// <param name="Commune">The neighbouring municipality the agreement is with.</param>
/// <param name="Streets">The street rows the agreement covers.</param>
public sealed record ReferenceToleranceResponse(string Code, string Label, string Commune, IReadOnlyList<ReferenceStreetResponse> Streets);
