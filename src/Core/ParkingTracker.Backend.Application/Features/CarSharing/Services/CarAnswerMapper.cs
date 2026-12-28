using ParkingTracker.Contracts.Features.CarSharing;
using ParkingTracker.Contracts.Features.ParkingData.ParkingRules;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;

namespace ParkingTracker.Backend.Application.Features.CarSharing.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns a decision into the answer the second person of a car gets (ADR-0058). It takes over the verdicts, the tariff of
///              the street and three cautions, and nothing else: reasons and their arguments can name what is on the owner's card.
/// </summary>
public static class CarAnswerMapper
{
	#region Public Methods
	/// <summary>
	/// Builds the answer.
	/// </summary>
	/// <param name="decision">The decision made with the owner's card.</param>
	/// <param name="parkedAt">When the car was parked, so that the phone uses the answer for that car only.</param>
	/// <param name="decidedAt">When the decision was made.</param>
	/// <returns>The answer.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="decision"/> is <see langword="null"/>.</exception>
	public static CarAnswerResponse ToResponse(SpotDecision decision, DateTimeOffset parkedAt, DateTimeOffset decidedAt)
	{
		ArgumentNullException.ThrowIfNull(decision);
		return new CarAnswerResponse(
			parkedAt,
			decidedAt,
			Shown(decision.Verdict),
			decision.PaidHoursVerdict is { } paid ? Shown(paid) : null,
			RuleOf(decision),
			CautionsOf(decision.Notes));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Names a verdict. "Check your card" becomes "check the signs", so that the answer says nothing about the card.
	/// </summary>
	/// <param name="verdict">The verdict.</param>
	/// <returns>The name.</returns>
	private static string Shown(Verdict verdict) => (verdict == Verdict.CheckCard ? Verdict.CheckSigns : verdict).ToString();

	/// <summary>
	/// Gives the tariff of the street, unless it could not be read.
	/// </summary>
	/// <param name="decision">The decision.</param>
	/// <returns>The rule, or <see langword="null"/>.</returns>
	private static ParkingRuleResponse? RuleOf(SpotDecision decision)
	{
		return decision.TariffRule is not { } rule || !string.IsNullOrEmpty(decision.Zone?.RuleError)
			? null
			: new ParkingRuleResponse(
				decision.Zone?.Surface.ZoneCode ?? string.Empty,
				rule.Type?.ToString(),
				rule.Name,
				[.. rule.PaidDays.OrderBy(day => ((int)day + 6) % 7).Select(day => day.ToString())],
				rule.StartHour,
				rule.EndHour,
				rule.PaidOnHolidays,
				rule.Charge60,
				rule.FreeTime,
				rule.MaxTime,
				rule.Fee);
	}

	/// <summary>
	/// Picks the cautions among the notes, each once.
	/// </summary>
	/// <param name="notes">The notes of the decision.</param>
	/// <returns>The cautions, in a fixed order.</returns>
	private static List<string> CautionsOf(IReadOnlyList<DecisionReason> notes)
	{
		(ReasonCode Code, string Caution)[] known =
		[
			(ReasonCode.Roadworks, CarAnswerCautions.Roadworks),
			(ReasonCode.RoadworksUnreachable, CarAnswerCautions.RoadworksUnknown),
			(ReasonCode.ReservedSpaceNearby, CarAnswerCautions.ReservedSpaceNearby),
		];
		return [.. known.Where(entry => notes.Any(note => note.Code == entry.Code)).Select(entry => entry.Caution)];
	}
	#endregion
}
