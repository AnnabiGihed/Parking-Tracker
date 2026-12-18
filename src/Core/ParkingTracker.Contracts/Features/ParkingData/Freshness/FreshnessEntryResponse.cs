namespace ParkingTracker.Contracts.Features.ParkingData.Freshness;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : How fresh the dataset of one source of one area is: the envelope every data answer carries (architecture 5.3).
/// </summary>
/// <param name="AreaCode">The code of the coverage area, for example <c>ixelles</c> or <c>region</c>.</param>
/// <param name="Source">The source: Zones, Spaces, Mailles, AddressPoints, Rules, Works, CarParks, Chargers, CityDocuments or AreaOutlines.</param>
/// <param name="VerifiedAt">When the dataset was last verified against upstream, or <see langword="null"/> when nothing was published.</param>
/// <param name="Status">Fresh, Stale, Failing or Missing; a data answer is only sent when every entry is Fresh.</param>
public sealed record FreshnessEntryResponse(string AreaCode, string Source, DateTimeOffset? VerifiedAt, string Status);
