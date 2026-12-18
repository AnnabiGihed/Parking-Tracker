using ParkingTracker.Contracts.Features.ParkingData.Freshness;

namespace ParkingTracker.Contracts.Features.ParkingData.OfficialDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The fingerprints of the official City documents and when they were last checked.
/// </summary>
/// <param name="Documents">The documents.</param>
/// <param name="CheckedAt">When the documents were last checked.</param>
/// <param name="Freshness">One entry per dataset used; the answer is only sent when every entry is Fresh.</param>
public sealed record OfficialListsStatusResponse(IReadOnlyList<OfficialDocumentResponse> Documents, DateTimeOffset CheckedAt, IReadOnlyList<FreshnessEntryResponse> Freshness);
