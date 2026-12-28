using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using PaidHoursCalculator = ParkingTracker.Domain.Features.PaidHours.Services.PaidHours;

namespace ParkingTracker.Domain.Features.Cars.ValueObjects.MoveCar;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The "move your car" alerts of a parked car (ADR-0056): the next starts of the paid hours, one alert 30 minutes
///              before each, seven days ahead so that they work without a connection. It lives in memory only; the phone keeps the
///              alarms and each refresh builds the plan again from a new spot answer.
/// </summary>
/// <param name="Starts">The next starts of the paid hours, earliest first; never empty when built by <see cref="From"/>.</param>
/// <param name="Kind">What the driver has to do at each start.</param>
public sealed record MoveCarPlan(IReadOnlyList<DateTimeOffset> Starts, MoveCarKind Kind)
{
	#region Constants
	/// <summary>
	/// The lowest notification id of an alert. The id follows from the day of the start, so that a later plan gives the same start the
	/// same id and an alarm that is still due can be told from the others.
	/// </summary>
	public const int FirstId = 4110;

	/// <summary>
	/// How many ids the alerts use, one per day in turn: more days than seven starts can span (two weeks per start are looked ahead,
	/// one more included), so that two starts of a plan never share an id.
	/// </summary>
	public const int IdCount = 128;

	/// <summary>
	/// How many starts of the paid hours are planned at once.
	/// </summary>
	public const int PlannedStarts = 7;
	#endregion

	#region Static Instances
	/// <summary>
	/// How long before the paid hours start the alert comes.
	/// </summary>
	public static readonly TimeSpan WarnBefore = TimeSpan.FromMinutes(30);
	#endregion

	#region Factory Methods
	/// <summary>
	/// Plans the alerts for a spot answer. Outside the paid hours the answer is "free now", so the verdict that applies during the
	/// paid hours (<see cref="SpotDecision.PaidHoursVerdict"/>) is used.
	/// </summary>
	/// <param name="decision">The answer for the place of the car.</param>
	/// <param name="now">The current moment.</param>
	/// <returns>
	/// The plan; "not needed" for a free, reserved or time-limited answer and when no paid hours come; "unknown" when the answer
	/// could not be checked, the paid hours could not be read, or paying applies but the rule is not known.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="decision"/> is <see langword="null"/>.</exception>
	public static MoveCarPlanning From(SpotDecision decision, DateTimeOffset now)
	{
		ArgumentNullException.ThrowIfNull(decision);
		var verdict = decision.Verdict == Verdict.FreeNow ? decision.PaidHoursVerdict : decision.Verdict;
		if (verdict is Verdict.Free or Verdict.Reserved or Verdict.TimeLimited)
		{
			return MoveCarPlanning.NotNeeded;
		}

		if (verdict is null or Verdict.CantVerify || !string.IsNullOrEmpty(decision.Zone?.RuleError) || decision.TariffRule is not { } rule)
		{
			return MoveCarPlanning.Unknown;
		}

		var starts = PaidHoursCalculator.NextStarts(rule, now, PlannedStarts);
		return starts.Count == 0
			? MoveCarPlanning.NotNeeded
			: new MoveCarPlanning(MoveCarPlanOutcome.Planned, new MoveCarPlan(starts, KindOf(verdict.Value, rule)));
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Plans the alerts still worth showing: each only when it is more than <see cref="ParkingTimer.MinimumLead"/> away.
	/// </summary>
	/// <param name="now">The current moment.</param>
	/// <param name="street">Where the car stands; nothing is added to the text when it is empty.</param>
	/// <returns>The alerts, earliest first.</returns>
	public IReadOnlyList<MoveCarReminder> Reminders(DateTimeOffset now, string street = "")
	{
		var where = street.Trim();
		return Starts
			.Select(start => new MoveCarReminder(IdOf(start), start - WarnBefore, start, Kind, where))
			.Where(reminder => IsAlertAhead(reminder.Start, now))
			.ToArray();
	}

	/// <summary>
	/// Finds the first planned start after a moment.
	/// </summary>
	/// <param name="instant">The moment.</param>
	/// <returns>The start, or <see langword="null"/> when every planned start has passed.</returns>
	public DateTimeOffset? NextStartAfter(DateTimeOffset instant)
	{
		return Starts.Where(start => start > instant).Select(start => (DateTimeOffset?)start).FirstOrDefault();
	}

	/// <summary>
	/// Finds the alert that is due: its moment has come but the paid hours have not started. The phone may still deliver it late, so
	/// planning again must leave its alarm in place.
	/// </summary>
	/// <param name="now">The current moment.</param>
	/// <returns>The id of the alert, or <see langword="null"/> when no alert is due.</returns>
	public int? DueAlertId(DateTimeOffset now)
	{
		return NextStartAfter(now) is { } start && !IsAlertAhead(start, now) ? IdOf(start) : null;
	}

	/// <summary>
	/// Tells whether the alert of a start can still come.
	/// </summary>
	/// <param name="start">The start of the paid hours.</param>
	/// <param name="now">The current moment.</param>
	/// <returns><see langword="true"/> when the alert is more than <see cref="ParkingTimer.MinimumLead"/> away.</returns>
	public static bool IsAlertAhead(DateTimeOffset start, DateTimeOffset now) => start - WarnBefore > now + ParkingTimer.MinimumLead;
	#endregion

	#region Private Helpers
	/// <summary>
	/// Gives the alert of a start its id, which depends on the day in Brussels only.
	/// </summary>
	/// <param name="start">The start of the paid hours.</param>
	/// <returns>The id, from <see cref="FirstId"/> on.</returns>
	private static int IdOf(DateTimeOffset start) => FirstId + (BrusselsTime.At(start).Date.DayNumber % IdCount);

	/// <summary>
	/// Tells what the driver has to do.
	/// </summary>
	/// <param name="verdict">The verdict during the paid hours.</param>
	/// <param name="rule">The rule of the zone.</param>
	/// <returns>The disc in a blue zone, pay for a paid verdict, otherwise check the card.</returns>
	private static MoveCarKind KindOf(Verdict verdict, ParkingRule rule)
	{
		return verdict switch
		{
			Verdict.ParkingDisc when rule.Type == ZoneType.Disk => MoveCarKind.Disc,
			Verdict.Pay => MoveCarKind.Pay,
			_ => MoveCarKind.Check,
		};
	}
	#endregion
}
