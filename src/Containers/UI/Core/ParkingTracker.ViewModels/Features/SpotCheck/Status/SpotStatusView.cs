using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.ViewModels.Features.SpotCheck.Status;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the verdict banner shows for one answer: the title, the icon, the "why" line, the tone, the "until" line, when the
///              answer was read, and what sits under the map (the notes, the tariff and which actions are offered). The texts are plain;
///              the screen escapes them when it renders.
/// </summary>
/// <param name="Title">The title in sentence case, for example <c>Pay here</c>.</param>
/// <param name="IconName">The name of the icon next to the title.</param>
/// <param name="Detail">The "why" line under the title.</param>
/// <param name="ColourKey">The tone of the banner, which is also its CSS class: <c>free</c>, <c>pay</c>, <c>check</c> or <c>unknown</c>.</param>
/// <param name="Notes">Extra remarks, for example roadworks.</param>
/// <param name="Tariff">The tariff text, or <see langword="null"/> when it is not shown.</param>
/// <param name="ShowParkedHere">Whether "I parked here" is offered.</param>
/// <param name="ShowPayApps">Whether the buttons of the payment applications are offered.</param>
/// <param name="IsIdle">Whether this is the invitation shown before any check.</param>
/// <param name="Until">The "until" line (when the rule changes, the limit), or <see langword="null"/> when the decision does not carry it.</param>
/// <param name="Freshness">When the answer was read, for example <c>Live · 14:05</c>, or <see langword="null"/> when it is not known.</param>
/// <param name="IsBusy">Whether a check is running, so that the banner shows a spinner instead of the icon.</param>
/// <param name="CanRetry">Whether "Try again" is offered, because the check failed for lack of a network.</param>
public sealed record SpotStatusView(
	string Title,
	string IconName,
	string Detail,
	string ColourKey,
	IReadOnlyList<string> Notes,
	string? Tariff,
	bool ShowParkedHere,
	bool ShowPayApps,
	bool IsIdle,
	string? Until = null,
	string? Freshness = null,
	bool IsBusy = false,
	bool CanRetry = false)
{
	#region Constants
	/// <summary>
	/// The tone of the banner for a green answer.
	/// </summary>
	public const string FreeTone = "free";

	/// <summary>
	/// The tone of the banner for a red answer.
	/// </summary>
	public const string PayTone = "pay";

	/// <summary>
	/// The tone of the banner for an answer that needs a look at the signs, the card or the number.
	/// </summary>
	public const string CheckTone = "check";

	/// <summary>
	/// The tone of the banner when there is no answer: before a check, while checking and when the spot cannot be verified.
	/// </summary>
	public const string UnknownTone = "unknown";
	#endregion

	#region Properties
	/// <summary>
	/// Gets the invitation shown before the first check. Its explanation says how to start. It is built on each read, so that it
	/// is written in the language the phone shows now.
	/// </summary>
	public static SpotStatusView Idle => new(SpotCheckTexts.IdleTitle, "pin", SpotCheckTexts.IdleDetail, UnknownTone, [], null, false, false, true);
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates the view shown while a check runs.
	/// </summary>
	/// <param name="detail">What the app is waiting for.</param>
	/// <returns>The view with the unknown tone and a spinner.</returns>
	public static SpotStatusView Checking(string detail)
	{
		return new SpotStatusView(SpotCheckTexts.CheckingTitle, "pin", detail, UnknownTone, [], null, false, false, false, IsBusy: true);
	}
	#endregion
}
