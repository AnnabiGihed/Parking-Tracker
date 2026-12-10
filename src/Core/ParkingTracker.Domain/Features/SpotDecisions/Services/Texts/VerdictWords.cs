using ParkingTracker.Domain.Features.PaidHours.Services;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;

namespace ParkingTracker.Domain.Features.SpotDecisions.Services.Texts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The words of each verdict in sentence case (ui-design.md section 4.1), shared by the verdict banner and the parking alert so
///              that the two never say different things about the same spot.
/// </summary>
public static class VerdictWords
{
	#region Public Methods
	/// <summary>
	/// Gets the title of a decision as the verdict banner shows it, for example <c>Free with your card</c> or <c>Pay here</c>.
	/// </summary>
	/// <param name="decision">The decision.</param>
	/// <returns>The title in sentence case.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="decision"/> is <see langword="null"/>.</exception>
	public static string TitleOf(SpotDecision decision)
	{
		ArgumentNullException.ThrowIfNull(decision);
		return decision.Verdict switch
		{
			Verdict.Free => "Free with your card",
			Verdict.FreeNow => "Free right now",
			Verdict.TimeLimited => TariffText.Minutes(decision.Zone?.Rule?.MaxTime) is { } limit ? $"Free for {limit}" : "Free for a limited time",
			Verdict.Pay => "Pay here",
			Verdict.Reserved => "Don't park here",
			Verdict.ParkingDisc => "Use your parking disc",
			Verdict.CheckNumber => "Check the house number",
			Verdict.CheckCard => "Check your card",
			Verdict.CheckSigns => "Follow the signs",
			_ => "Can't check right now",
		};
	}

	/// <summary>
	/// Gets the title of the parking alert: the verdict first, in the words of the banner, and for a pay zone with the reason, so that
	/// the lock screen says what happened to the car.
	/// </summary>
	/// <param name="decision">The decision for the place where the car stopped.</param>
	/// <returns>The title in sentence case, for example <c>Pay: you parked in a pay zone</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="decision"/> is <see langword="null"/>.</exception>
	public static string AlertTitleOf(SpotDecision decision)
	{
		ArgumentNullException.ThrowIfNull(decision);
		return decision.Verdict == Verdict.Pay ? "Pay: you parked in a pay zone" : TitleOf(decision);
	}
	#endregion
}
