namespace ParkingTracker.Contracts.Features.ReferenceData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One street row of a sector or of a tolerance agreement: the street and what is covered on each side, as the official
///              document writes it. What an empty side text means depends on the list the row sits in: in a sector it is the whole
///              side, in a tolerance agreement it is not covered.
/// </summary>
/// <param name="FrenchName">The French name of the street.</param>
/// <param name="DutchName">The Dutch name of the street.</param>
/// <param name="Odd">What the odd side covers, as written in the document; empty when the document says nothing.</param>
/// <param name="Even">What the even side covers, as written in the document; empty when the document says nothing.</param>
/// <param name="Postcode">The postcode the row is limited to, or <see langword="null"/>.</param>
public sealed record ReferenceStreetResponse(string FrenchName, string DutchName, string Odd, string Even, string? Postcode);
