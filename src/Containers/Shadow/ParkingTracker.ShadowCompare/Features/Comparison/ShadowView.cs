using System.Globalization;
using ParkingTracker.Application.Features.SpotDecisions.Texts;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.ShadowCompare.Features.Engines;

namespace ParkingTracker.ShadowCompare.Features.Comparison;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The part of a decision the comparison looks at, with the failure messages of both engines replaced by one placeholder, as
///              the parity tests replace the messages of the unpublished sources, so a difference of wording never counts as a difference of answer.
/// </summary>
/// <param name="Verdict">The verdict.</param>
/// <param name="ZoneId">The identifier of the zone surface, or <see langword="null"/>.</param>
/// <param name="Tariff">The tariff, or <see langword="null"/>.</param>
/// <param name="Detail">The detail text, normalised.</param>
/// <param name="Notes">The notes, normalised.</param>
/// <param name="SourceFailed">Whether a source of this engine failed or was not fresh while it answered.</param>
public sealed record ShadowView(Verdict Verdict, string? ZoneId, string? Tariff, string Detail, IReadOnlyList<string> Notes, bool SourceFailed)
{
	#region Constants
	/// <summary>
	/// The text a failure message is replaced by.
	/// </summary>
	public const string FailurePlaceholder = "<source failure>"; // not-user-text: diagnostic of the comparison tool, never shown to a driver
	#endregion

	#region Static Instances
	/// <summary>
	/// The language both decisions are written in before they are compared and stored, so that the stored columns and the classification do not depend on the language of anyone.
	/// </summary>
	private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");
	#endregion

	#region Properties
	/// <summary>
	/// Gets a value indicating whether the engine could not verify because of a source, not because of the question: only
	/// such an answer says nothing about the published data.
	/// </summary>
	public bool CannotVerifyBecauseOfASource => Verdict == Verdict.CantVerify && SourceFailed;
	#endregion

	#region Factory Methods
	/// <summary>
	/// Makes the view of an engine's answer.
	/// </summary>
	/// <param name="answer">The answer.</param>
	/// <param name="messages">Every failure message of both engines, which are replaced.</param>
	/// <returns>The view.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static ShadowView From(EngineAnswer answer, IReadOnlyCollection<string> messages)
	{
		ArgumentNullException.ThrowIfNull(answer);
		ArgumentNullException.ThrowIfNull(messages);
		var decision = answer.Decision;
		return new ShadowView(
			decision.Verdict,
			decision.Zone?.Surface.Id,
			DecisionTextFormatter.Tariff(decision, English),
			Normalise(DecisionTextFormatter.Detail(decision, English), messages) ?? string.Empty,
			[.. DecisionTextFormatter.Notes(decision, English).Select(note => Normalise(note, messages) ?? string.Empty)],
			answer.Failures.Count > 0);
	}

	/// <summary>
	/// Replaces the failure messages in a text.
	/// </summary>
	/// <param name="text">The text, or <see langword="null"/>.</param>
	/// <param name="messages">The messages to replace.</param>
	/// <returns>The text with the messages replaced, longest first.</returns>
	public static string? Normalise(string? text, IReadOnlyCollection<string> messages)
	{
		ArgumentNullException.ThrowIfNull(messages);
		if (text is null)
		{
			return null;
		}

		var result = text;
		foreach (var message in messages.Where(known => known.Length > 0).Distinct(StringComparer.Ordinal).OrderByDescending(known => known.Length))
		{
			result = result.Replace(message, FailurePlaceholder, StringComparison.Ordinal);
		}

		return result;
	}
	#endregion
}
