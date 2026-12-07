using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects;
using ParkingTracker.ViewModels.Features.SpotCheck;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.ViewModels.Features.Places;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The verdict chip on the row of a saved place in the Places tab (ui-design.md section 5.4): the words and the tone of
///              the answer, or a spinner while the answer is read. The tone comes from <see cref="SpotStatusPresenter.ToneOf"/>, the
///              mapping the verdict banner uses, so a place is never green on its row and red on the banner. A place with no real
///              answer says why (<see cref="Problem"/> and <see cref="Reason"/>) and what the chip does: "Set spot" for a place saved
///              on a building, "Retry" for an answer that could not be read. The words live in <c>PlacesTexts.resx</c>.
/// </summary>
/// <param name="Text">The words of the chip: <c>Free</c>, <c>Pay</c>, <c>Check</c>, <c>Set spot</c> or <c>Retry</c>; empty while loading.</param>
/// <param name="Tone">The tone and CSS class of the chip: <c>free</c>, <c>pay</c>, <c>check</c> or <c>unknown</c>.</param>
/// <param name="IsLoading">Whether the answer is still being read, so that the chip shows a spinner.</param>
/// <param name="Problem">Why the place has no real answer, or <see cref="PlaceProblem.None"/>.</param>
/// <param name="Reason">The sentence that tells the user why and what to do, or <see langword="null"/> when the place has an answer.</param>
public sealed record PlaceVerdict(string Text, string Tone, bool IsLoading = false, PlaceProblem Problem = PlaceProblem.None, string? Reason = null)
{
	#region Static Instances
	/// <summary>
	/// The chip shown while the answer is read.
	/// </summary>
	public static readonly PlaceVerdict Loading = new(string.Empty, SpotStatusView.UnknownTone, true);
	#endregion

	#region Properties
	/// <summary>
	/// Gets a value indicating whether the chip is an action: the place has no real answer and a tap on the chip helps.
	/// </summary>
	public bool IsAction => Problem != PlaceProblem.None;
	#endregion

	#region Factory Methods
	/// <summary>
	/// Builds the chip for a decision.
	/// </summary>
	/// <param name="decision">The decision of the Domain for the place.</param>
	/// <returns>The chip, with the tone of the verdict banner; a place off the street or not verified is an action.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="decision"/> is <see langword="null"/>.</exception>
	public static PlaceVerdict From(SpotDecision decision)
	{
		ArgumentNullException.ThrowIfNull(decision);
		if (decision.IsOffStreet)
		{
			return new PlaceVerdict(PlacesTexts.ChipSetSpot, SpotStatusView.CheckTone, false, PlaceProblem.OffStreet, PlacesTexts.OffStreetReason);
		}

		if (decision.Verdict == Verdict.CantVerify)
		{
			return new PlaceVerdict(PlacesTexts.ChipRetry, SpotStatusView.UnknownTone, false, PlaceProblem.CantVerify, decision.Detail);
		}

		var tone = SpotStatusPresenter.ToneOf(decision);
		return new PlaceVerdict(TextOf(tone), tone);
	}

	/// <summary>
	/// Builds the chip of a place whose check failed, which is never green because the app never guesses free (ADR-0024).
	/// </summary>
	/// <returns>The chip that decides the place again when tapped.</returns>
	public static PlaceVerdict Failed()
	{
		return new PlaceVerdict(PlacesTexts.ChipRetry, SpotStatusView.UnknownTone, false, PlaceProblem.Failed, PlacesTexts.FailedReason);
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
		SpotStatusView.FreeTone => PlacesTexts.ChipFree,
		SpotStatusView.PayTone => PlacesTexts.ChipPay,
		_ => PlacesTexts.ChipCheck,
	};
	#endregion
}
