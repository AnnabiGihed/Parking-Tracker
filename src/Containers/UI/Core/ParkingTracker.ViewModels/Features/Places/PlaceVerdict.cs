using System.Globalization;
using System.Text;
using ParkingTracker.Application.Features.SpotDecisions.Texts;
using ParkingTracker.Domain.Features.SpotDecisions.Services.Deciders;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.ViewModels.Features.SpotCheck.Search;
using ParkingTracker.ViewModels.Features.SpotCheck.Status;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.ViewModels.Features.Places;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The verdict chip on the row of a saved place in the Places tab (ui-design.md section 5.4): the words and the tone of
///              the answer, or a spinner while the answer is read. The tone comes from <see cref="SpotStatusPresenter.ToneOf"/>, the
///              mapping the verdict banner uses, so a place is never green on its row and red on the banner. A place saved on a
///              building has no rules of its own, so its chip tells the nearest free spot for the card ("Free · 120 m", with the
///              street in <see cref="Reason"/>) or that there is none within the search area. A place with no real answer says why
///              (<see cref="Problem"/> and <see cref="Reason"/>) and its chip is "Retry". The words live in <c>PlacesTexts.resx</c>.
/// </summary>
/// <param name="Text">The words of the chip: <c>Free</c>, <c>Free · 120 m</c>, <c>No free spot</c>, <c>Pay</c>, <c>Check</c> or <c>Retry</c>; empty while loading.</param>
/// <param name="Tone">The tone and CSS class of the chip: <c>free</c>, <c>pay</c>, <c>check</c> or <c>unknown</c>.</param>
/// <param name="IsLoading">Whether the answer is still being read, so that the chip shows a spinner.</param>
/// <param name="Problem">Why the place has no real answer, or <see cref="PlaceProblem.None"/>.</param>
/// <param name="Reason">The line under the row: why the place has no answer, the free spot nearby, or that there is none; <see langword="null"/> when there is nothing to add.</param>
public sealed record PlaceVerdict(string Text, string Tone, bool IsLoading = false, PlaceProblem Problem = PlaceProblem.None, string? Reason = null)
{
	#region Constants
	/// <summary>
	/// The length of a degree of latitude in metres, to tell the search radius in words.
	/// </summary>
	private const double MetresPerDegreeOfLatitude = 111320;

	/// <summary>
	/// The step the search radius is rounded to when it is told to the user.
	/// </summary>
	private const double RadiusStepMetres = 50;
	#endregion

	#region Static Instances
	/// <summary>
	/// The chip shown while the answer is read.
	/// </summary>
	public static readonly PlaceVerdict Loading = new(string.Empty, SpotStatusView.UnknownTone, true);
	#endregion

	#region Properties
	/// <summary>
	/// Gets the radius of the free-spot search in metres, taken from the search constant of the Domain and rounded to 50 m.
	/// </summary>
	public static double SearchRadiusMetres => Math.Round(AreaDecider.SearchDelta * MetresPerDegreeOfLatitude / RadiusStepMetres) * RadiusStepMetres;

	/// <summary>
	/// Gets a value indicating whether the chip is an action: the place has no real answer and a tap on the chip decides it again.
	/// </summary>
	public bool IsAction => Problem != PlaceProblem.None;
	#endregion

	#region Factory Methods
	/// <summary>
	/// Builds the chip for a decision.
	/// </summary>
	/// <param name="decision">The decision of the Domain for the place.</param>
	/// <returns>The chip, with the tone of the verdict banner; a place that could not be verified is an action; a Pay answer that comes from the card, not from a zone, carries its reason.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="decision"/> is <see langword="null"/>.</exception>
	public static PlaceVerdict From(SpotDecision decision)
	{
		ArgumentNullException.ThrowIfNull(decision);
		if (decision.Verdict == Verdict.CantVerify)
		{
			return new PlaceVerdict(PlacesTexts.ChipRetry, SpotStatusView.UnknownTone, false, PlaceProblem.CantVerify, DecisionTextFormatter.Detail(decision, CultureInfo.CurrentUICulture));
		}

		var tone = SpotStatusPresenter.ToneOf(decision);
		return new PlaceVerdict(TextOf(tone), tone, false, PlaceProblem.None, IsCardAnswer(decision) ? DecisionTextFormatter.Detail(decision, CultureInfo.CurrentUICulture) : null);
	}

	/// <summary>
	/// Builds the chip of a place saved off the street, for which a free spot was found nearby.
	/// </summary>
	/// <param name="spot">The nearest free spot for the card.</param>
	/// <returns>A free chip with the distance, and the street and distance as the line under the row.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="spot"/> is <see langword="null"/>.</exception>
	public static PlaceVerdict Nearby(FreeSpot spot)
	{
		ArgumentNullException.ThrowIfNull(spot);
		var metres = NearestSpotViewModel.Round(spot.Metres).ToString(CultureInfo.InvariantCulture);
		return new PlaceVerdict(
			string.Format(CultureInfo.InvariantCulture, Format(PlacesTexts.ChipFreeNearby), metres),
			SpotStatusView.FreeTone,
			false,
			PlaceProblem.None,
			string.Format(CultureInfo.InvariantCulture, Format(PlacesTexts.NearbySpotNote), spot.Label, metres));
	}

	/// <summary>
	/// Builds the chip of a place whose free-spot search cannot run, for example because the card is expired or a street list is in doubt.
	/// </summary>
	/// <param name="reason">The sentence that tells the user why and what to do.</param>
	/// <returns>A "Retry" chip with the reason, which is not kept.</returns>
	public static PlaceVerdict Unavailable(string reason)
	{
		return new PlaceVerdict(PlacesTexts.ChipRetry, SpotStatusView.UnknownTone, false, PlaceProblem.CantVerify, reason);
	}

	/// <summary>
	/// Builds the chip of a place saved off the street, for which no free spot for the card exists within the search area.
	/// </summary>
	/// <returns>A chip in the pay tone, with the search radius as the line under the row.</returns>
	public static PlaceVerdict NoSpot()
	{
		return new PlaceVerdict(PlacesTexts.ChipNoSpot, SpotStatusView.PayTone, false, PlaceProblem.None, string.Format(CultureInfo.InvariantCulture, Format(PlacesTexts.NoSpotNote), SearchRadiusMetres));
	}

	/// <summary>
	/// Tells whether the answer is final for the place itself, so that no free spot is searched: the card is free here, or the answer
	/// comes from the card (not set up, expired) and no spot would change it.
	/// </summary>
	/// <param name="decision">The decision of the Domain for the place.</param>
	/// <returns><see langword="true"/> for a free, free-now, time-limited or card-based answer.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="decision"/> is <see langword="null"/>.</exception>
	public static bool IsAnswerAtPlace(SpotDecision decision)
	{
		ArgumentNullException.ThrowIfNull(decision);
		return decision.Verdict is Verdict.Free or Verdict.FreeNow or Verdict.TimeLimited || IsCardAnswer(decision);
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
	/// Parses a resource text with placeholders, read each time so that it follows the language of the user.
	/// </summary>
	/// <param name="text">The text of the resource.</param>
	/// <returns>The format to fill.</returns>
	private static CompositeFormat Format(string text) => CompositeFormat.Parse(text);

	/// <summary>
	/// Tells whether a Pay decision comes from the card, which the Domain answers before any street is read, so it has no zone.
	/// </summary>
	/// <param name="decision">The decision.</param>
	/// <returns><see langword="true"/> for Pay without a zone.</returns>
	private static bool IsCardAnswer(SpotDecision decision) => decision.Verdict == Verdict.Pay && decision.Zone is null;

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
