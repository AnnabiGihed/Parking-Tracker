using ParkingTracker.Contracts.Features.ParkingData.OfficialDocuments;

namespace ParkingTracker.Contracts.Features.ReferenceData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One residents' sector with the streets it covers, the official documents it was built from and its tolerance agreements.
/// </summary>
/// <param name="Id">The stable identifier, for example <c>pentagone</c>.</param>
/// <param name="Name">The French display name.</param>
/// <param name="NameNl">The Dutch display name.</param>
/// <param name="Municipality">The identifier of the municipality the sector belongs to, or <see langword="null"/>.</param>
/// <param name="Area">The bounds of the sector, or <see langword="null"/> when the sector has none.</param>
/// <param name="Sources">The fingerprints of the official documents the sector was built from.</param>
/// <param name="Streets">The street rows of the sector.</param>
/// <param name="Tolerances">The tolerance agreements of the sector.</param>
public sealed record ReferenceSectorResponse(
	string Id,
	string Name,
	string NameNl,
	string? Municipality,
	ReferenceSectorAreaResponse? Area,
	IReadOnlyList<OfficialDocumentResponse> Sources,
	IReadOnlyList<ReferenceStreetResponse> Streets,
	IReadOnlyList<ReferenceToleranceResponse> Tolerances);
