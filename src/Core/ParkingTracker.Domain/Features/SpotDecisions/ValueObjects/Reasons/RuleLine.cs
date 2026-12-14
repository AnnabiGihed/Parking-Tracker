using ParkingTracker.Domain.Features.Sectors.ValueObjects.StreetSides;

namespace ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The rules of a street for one source, as the decision shows them: what the odd side and the even side cover. It holds
///              only plain values, so that two reasons that show the same rules are equal.
/// </summary>
/// <param name="Label">The agreement the rules come from, or <see langword="null"/> for the card's own sector.</param>
/// <param name="OddKind">How the odd side is treated.</param>
/// <param name="OddText">The rule of the odd side as the list prints it; empty unless it is a list of numbers or a condition.</param>
/// <param name="EvenKind">How the even side is treated.</param>
/// <param name="EvenText">The rule of the even side as the list prints it; empty unless it is a list of numbers or a condition.</param>
public sealed record RuleLine(string? Label, SideRuleKind OddKind, string OddText, SideRuleKind EvenKind, string EvenText);
