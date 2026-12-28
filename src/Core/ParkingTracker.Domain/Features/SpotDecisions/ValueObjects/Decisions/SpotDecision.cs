using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.ZoneReadings;
using ParkingTracker.Domain.Features.Zones.ValueObjects;

namespace ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The answer to "may I park here with my card?": a verdict with its reason, notes about reserved spaces and roadworks,
///              and the rule of the zone. The reason and the notes are codes with arguments (<see cref="DecisionReason"/>): the
///              Application layer writes them, with the headline of the verdict, in the language of the user.
/// </summary>
/// <param name="Verdict">The headline answer.</param>
/// <param name="Reason">The explanation.</param>
/// <param name="Notes">Extra remarks, most important first; empty when there are none.</param>
/// <param name="TariffRule">The parking rule of the zone, whose tariff the user sees, or <see langword="null"/> when unknown.</param>
/// <param name="Zone">The street surface and rule the answer is based on, or <see langword="null"/> when none was found.</param>
/// <param name="ReservedSpace">The reserved space you are standing on, for <see cref="Verdict.Reserved"/>; otherwise <see langword="null"/>.</param>
/// <param name="PaidHoursVerdict">The verdict that applies during the paid hours, for <see cref="Verdict.FreeNow"/>; otherwise <see langword="null"/>.</param>
public sealed record SpotDecision(
	Verdict Verdict,
	DecisionReason Reason,
	IReadOnlyList<DecisionReason> Notes,
	ParkingRule? TariffRule,
	ZoneReading? Zone,
	ReservedSpace? ReservedSpace,
	Verdict? PaidHoursVerdict = null)
{
	#region Properties
	/// <summary>
	/// Gets a value indicating whether the answer is "can't verify" because there is no network, so that a new try can help.
	/// </summary>
	public bool IsOffline => Verdict == Verdict.CantVerify && Reason.Code is ReasonCode.Offline or ReasonCode.ConnectionLost;

	/// <summary>
	/// Gets a value indicating whether the answer is "can't verify" because the point is not on a street, so that moving the point can help.
	/// </summary>
	public bool IsOffStreet => Verdict == Verdict.CantVerify && Reason.Code == ReasonCode.OffStreet;

	/// <summary>
	/// Gets the colour of the answer: green for free, red for pay, grey for everything uncertain.
	/// </summary>
	public SpotStatus Status => Verdict switch
	{
		Verdict.Free or Verdict.FreeNow => SpotStatus.Free,
		Verdict.Pay or Verdict.Reserved => SpotStatus.Pay,
		_ => SpotStatus.Unknown,
	};
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates an answer without notes and tariff.
	/// </summary>
	/// <param name="verdict">Headline answer of the decision.</param>
	/// <param name="reason">Explanation for the user.</param>
	/// <param name="zone">The street surface and rule the answer is based on, or <see langword="null"/>.</param>
	/// <returns>Decision carrying the verdict and the reason.</returns>
	public static SpotDecision Create(Verdict verdict, DecisionReason reason, ZoneReading? zone = null)
	{
		return new SpotDecision(verdict, reason, [], null, zone, null);
	}

	/// <summary>
	/// Creates the answer "can't verify".
	/// </summary>
	/// <param name="reason">Why the answer could not be confirmed.</param>
	/// <param name="zone">The street surface and rule found so far, or <see langword="null"/>.</param>
	/// <returns>Decision stating that the spot could not be verified.</returns>
	public static SpotDecision CantVerify(DecisionReason reason, ZoneReading? zone = null)
	{
		return Create(Verdict.CantVerify, reason, zone);
	}
	#endregion
}
