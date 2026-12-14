using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.StreetSides;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;

namespace ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Surfaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The street of the card's sector that matches the surface, with the rule sets that apply in its municipality.
/// </summary>
/// <param name="Street">The street of the sector.</param>
/// <param name="Sets">The rule sets that apply to the card; never empty when house numbers are looked at.</param>
/// <param name="Rules">The rule sets as the argument of a reason, for the answer.</param>
internal sealed record StreetMatch(StreetRules Street, IReadOnlyList<RuleSet> Sets, ReasonArgument Rules);
