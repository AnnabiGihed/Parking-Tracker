using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects;
using ParkingTracker.ViewModels.Features.SpotCheck;

namespace ParkingTracker.ViewModels.Features.Places;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The verdict chip on the row of a saved place in the Places tab (ui-design.md section 5.4): the words and the tone of
///              the answer, or a spinner while the answer is read. The tone comes from <see cref="SpotStatusPresenter.ToneOf"/>, the
///              mapping the verdict banner uses, so a place is never green on its row and red on the banner.
/// </summary>
/// <param name="Text">The words of the chip: <c>Free</c>, <c>Pay</c>, <c>Check</c> or <c>Can't check</c>; empty while loading.</param>
/// <param name="Tone">The tone and CSS class of the chip: <c>free</c>, <c>pay</c>, <c>check</c> or <c>unknown</c>.</param>
/// <param name="IsLoading">Whether the answer is still being read, so that the chip shows a spinner.</param>
public sealed record PlaceVerdict(string Text, string Tone, bool IsLoading = false)
{
	#region Constants
	/// <summary>
	/// The words of a place whose answer is green.
	/// </summary>
	public const string FreeText = "Free";

	/// <summary>
	/// The words of a place where paid parking applies.
	/// </summary>
	public const string PayText = "Pay";

	/// <summary>
	/// The words of a place that needs a look at the signs, the card or the house number.
	/// </summary>
	public const string CheckText = "Check";

	/// <summary>
	/// The words of a place whose answer could not be read; never green, because the app never guesses free (ADR-0024).
	/// </summary>
	public const string CantCheckText = "Can't check";
	#endregion

	#region Static Instances
	/// <summary>
	/// The chip shown while the answer is read.
	/// </summary>
	public static readonly PlaceVerdict Loading = new(string.Empty, SpotStatusView.UnknownTone, true);

	/// <summary>
	/// The chip shown when the answer could not be read.
	/// </summary>
	public static readonly PlaceVerdict CantCheck = new(CantCheckText, SpotStatusView.UnknownTone);
	#endregion

	#region Factory Methods
	/// <summary>
	/// Builds the chip for a decision.
	/// </summary>
	/// <param name="decision">The decision of the Domain for the place.</param>
	/// <returns>The chip, with the tone of the verdict banner.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="decision"/> is <see langword="null"/>.</exception>
	public static PlaceVerdict From(SpotDecision decision)
	{
		ArgumentNullException.ThrowIfNull(decision);
		var tone = SpotStatusPresenter.ToneOf(decision);
		return new PlaceVerdict(TextOf(tone), tone);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Gives the words of a tone.
	/// </summary>
	/// <param name="tone">The tone of the verdict.</param>
	/// <returns>The words of the chip.</returns>
	private static string TextOf(string tone) => tone switch
	{
		SpotStatusView.FreeTone => FreeText,
		SpotStatusView.PayTone => PayText,
		SpotStatusView.CheckTone => CheckText,
		_ => CantCheckText,
	};
	#endregion
}
