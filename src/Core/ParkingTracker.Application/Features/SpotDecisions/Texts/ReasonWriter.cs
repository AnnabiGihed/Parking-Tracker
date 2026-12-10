using System.Globalization;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;

namespace ParkingTracker.Application.Features.SpotDecisions.Texts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Writes one <see cref="DecisionReason"/>: it writes each argument by its type and puts the arguments in the format
///              string of the code, whose numbered placeholders are the arguments in order.
/// </summary>
internal static class ReasonWriter
{
	#region Internal Methods
	/// <summary>
	/// Writes a reason.
	/// </summary>
	/// <param name="reason">The reason.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The sentence.</returns>
	internal static string Write(DecisionReason reason, CultureInfo culture)
	{
		if (reason.Code == ReasonCode.MunicipalityNote)
		{
			return WriteMunicipalityNote(reason, culture);
		}

		var template = DecisionTextLookup.Get(reason.Code.ToString(), culture);
		var arguments = reason.Arguments.Select(argument => (object)WriteArgument(argument, culture)).ToArray();
		return string.Format(culture, template, arguments);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Writes the note of a municipality: its argument is the note key, which names the text. A key without a text, or no key, gives an
	/// empty note rather than an error, because the keys come from the reference data and a wrong one must not stop a spot answer.
	/// </summary>
	/// <param name="reason">The reason with the note key as its argument.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The note; empty when the key has no text.</returns>
	private static string WriteMunicipalityNote(DecisionReason reason, CultureInfo culture)
	{
		var key = reason.Arguments.OfType<ReasonArgument.RawArgument>().FirstOrDefault()?.Text;
		return string.IsNullOrEmpty(key) ? string.Empty : DecisionTextLookup.Find($"MunicipalityNote_{key}", culture) ?? string.Empty;
	}

	/// <summary>
	/// Writes one argument.
	/// </summary>
	/// <param name="argument">The argument.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The argument as text.</returns>
	private static string WriteArgument(ReasonArgument argument, CultureInfo culture)
	{
		return argument switch
		{
			ReasonArgument.NameArgument name => DecisionTextFormatter.IsDutch(culture) ? name.Dutch : name.French,
			ReasonArgument.HouseNumbersArgument numbers => string.Join(", ", numbers.Numbers),
			ReasonArgument.DateArgument date => WriteDate(date.Iso),
			ReasonArgument.MomentArgument moment => DecisionTextFormatter.Moment(moment.Value, culture),
			ReasonArgument.MetresArgument metres => metres.Value.ToString(CultureInfo.InvariantCulture),
			ReasonArgument.RuleArgument rule => DecisionTextFormatter.Schedule(rule.Value, culture),
			ReasonArgument.ColourArgument colour => DecisionTextFormatter.Colour(colour.Code, culture),
			ReasonArgument.ReservationArgument reservation => DecisionTextFormatter.Reservation(reservation.Type, culture),
			ReasonArgument.RawArgument raw => raw.Text,
			ReasonArgument.RulesArgument rules => WriteRules(rules, culture),
			ReasonArgument.NestedArgument nested => Write(nested.Reason, culture),
			_ => throw new ArgumentOutOfRangeException(nameof(argument), argument, null),
		};
	}

	/// <summary>
	/// Writes a date <c>yyyy-MM-dd</c> as day, month and year, the way the first version of the app did.
	/// </summary>
	/// <param name="iso">The date as <c>yyyy-MM-dd</c>, or empty.</param>
	/// <returns>The date as <c>dd/MM/yyyy</c>; <c>?</c> for no date.</returns>
	private static string WriteDate(string iso)
	{
		return string.IsNullOrEmpty(iso) ? "?" : string.Join('/', iso.Split('-').Reverse());
	}

	/// <summary>
	/// Writes the rules of a street: one part per source, separated by a semicolon.
	/// </summary>
	/// <param name="rules">The rules.</param>
	/// <param name="culture">The language to write in.</param>
	/// <returns>The rules as text.</returns>
	private static string WriteRules(ReasonArgument.RulesArgument rules, CultureInfo culture)
	{
		var template = DecisionTextLookup.Get("RuleLine", culture);
		return string.Join("; ", rules.Lines.Select(line => string.Format(
			culture,
			template,
			line.Label ?? DecisionTextLookup.Get("RuleOwnSector", culture),
			DecisionTextFormatter.Side(line.OddKind, line.OddText, culture),
			DecisionTextFormatter.Side(line.EvenKind, line.EvenText, culture))));
	}
	#endregion
}
