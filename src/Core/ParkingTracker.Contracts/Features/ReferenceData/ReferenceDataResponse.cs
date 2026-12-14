namespace ParkingTracker.Contracts.Features.ReferenceData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The reference data of the phone in one answer (ADR-0043): the municipalities, the sectors of the City of Brussels and
///              the sectors that carry tolerance agreements, each with the moment it was published. The lists keep the order of the
///              seed files, which the phone relies on for the order of its pickers.
/// </summary>
/// <param name="Municipalities">The municipalities of the region.</param>
/// <param name="CitySectors">The residents' sectors of the City of Brussels. A street of a sector reads an empty side cell as the whole side.</param>
/// <param name="ToleranceSectors">The sectors that carry tolerance agreements with neighbouring municipalities.</param>
/// <param name="AsOf">When each of the three lists was published.</param>
public sealed record ReferenceDataResponse(
	IReadOnlyList<ReferenceMunicipalityResponse> Municipalities,
	IReadOnlyList<ReferenceSectorResponse> CitySectors,
	IReadOnlyList<ReferenceSectorResponse> ToleranceSectors,
	ReferenceDataAsOfResponse AsOf);
