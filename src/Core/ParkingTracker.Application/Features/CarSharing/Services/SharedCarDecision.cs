using System.Globalization;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Contracts.Features.CarSharing;
using ParkingTracker.Domain.Features.PaidHours.Services;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;

namespace ParkingTracker.Application.Features.CarSharing.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns the answer of the server into a decision: the verdict, the rule, until when it holds, and the cautions. No card, sector
///              or municipality is part of it.
/// </summary>
public static class SharedCarDecision
{
	#region Public Methods
	/// <summary>
	/// Builds the decision of an answer.
	/// </summary>
	/// <param name="answer">The answer.</param>
	/// <param name="now">The current moment, against which "until when" is worked out.</param>
	/// <returns>The decision.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="answer"/> is <see langword="null"/>.</exception>
	public static SpotDecision From(CarAnswer answer, DateTimeOffset now)
	{
		ArgumentNullException.ThrowIfNull(answer);
		return new SpotDecision(answer.Verdict, ReasonOf(answer.Rule, now), CautionsOf(answer.Cautions), answer.Rule, null, null, answer.PaidHoursVerdict);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Says what the answer is about and, with a rule, until when the paid hours run or when they start again.
	/// </summary>
	/// <param name="rule">The rule, or <see langword="null"/>.</param>
	/// <param name="now">The current moment.</param>
	/// <returns>The reason.</returns>
	private static DecisionReason ReasonOf(ParkingRule? rule, DateTimeOffset now)
	{
		if (rule is not null && PaidHours.IsPaidAt(rule, now) && PaidHours.NextEnd(rule, now) is { } end)
		{
			var today = BrusselsTime.At(now);
			var until = BrusselsTime.At(end);
			var moment = new PaidMoment(until.Date.DayNumber - today.Date.DayNumber, until.Day, TimeOnly.MinValue.AddMinutes(until.MinuteOfDay).ToString("HH:mm", CultureInfo.InvariantCulture));
			return DecisionReason.Of(ReasonCode.SharedPaidUntil, ReasonArgument.Moment(moment));
		}

		return PaidHours.NextPaid(rule, now) is { } next
			? DecisionReason.Of(ReasonCode.SharedAnswerNext, ReasonArgument.Moment(next))
			: DecisionReason.Of(ReasonCode.SharedAnswer);
	}

	/// <summary>
	/// Turns the codes of the cautions into notes; a code this version does not know is left out.
	/// </summary>
	/// <param name="cautions">The codes.</param>
	/// <returns>The notes.</returns>
	private static List<DecisionReason> CautionsOf(IReadOnlyList<string> cautions)
	{
		(string Caution, ReasonCode Code)[] known =
		[
			(CarAnswerCautions.Roadworks, ReasonCode.SharedRoadworks),
			(CarAnswerCautions.RoadworksUnknown, ReasonCode.RoadworksUnreachable),
			(CarAnswerCautions.ReservedSpaceNearby, ReasonCode.SharedReservedNearby),
		];
		return [.. known.Where(entry => cautions.Contains(entry.Caution, StringComparer.Ordinal)).Select(entry => DecisionReason.Of(entry.Code))];
	}
	#endregion
}
