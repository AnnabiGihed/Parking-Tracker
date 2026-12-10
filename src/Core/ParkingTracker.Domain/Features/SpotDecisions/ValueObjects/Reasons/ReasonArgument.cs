using ParkingTracker.Domain.Features.PaidHours.ValueObjects;

namespace ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A typed value of a <see cref="DecisionReason"/>: a place name, house numbers, a date, a moment, a distance, a rule, a
///              colour, a reservation, text taken from a source, or another reason. The type tells the Application layer how to write
///              the value in each language. Arguments are compared by value.
/// </summary>
public abstract record ReasonArgument
{
	#region Factory Methods
	/// <summary>
	/// Creates a place name.
	/// </summary>
	/// <param name="french">The French name, which is also the English one.</param>
	/// <param name="dutch">The Dutch name; the French one is used when there is none.</param>
	/// <returns>The argument.</returns>
	public static ReasonArgument Name(string french, string? dutch = null) => new NameArgument(french, string.IsNullOrEmpty(dutch) ? french : dutch);

	/// <summary>
	/// Creates a list of house numbers.
	/// </summary>
	/// <param name="numbers">The numbers as written on the houses.</param>
	/// <returns>The argument.</returns>
	public static ReasonArgument HouseNumbers(IEnumerable<string> numbers)
	{
		ArgumentNullException.ThrowIfNull(numbers);
		return new HouseNumbersArgument(numbers.ToArray());
	}

	/// <summary>
	/// Creates a calendar date.
	/// </summary>
	/// <param name="isoDate">The date as <c>yyyy-MM-dd</c>, or <see langword="null"/> when it is not known.</param>
	/// <returns>The argument.</returns>
	public static ReasonArgument Date(string? isoDate) => new DateArgument(isoDate ?? string.Empty);

	/// <summary>
	/// Creates a calendar date.
	/// </summary>
	/// <param name="date">The date.</param>
	/// <returns>The argument.</returns>
	public static ReasonArgument Date(DateOnly date) => new DateArgument(date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));

	/// <summary>
	/// Creates a moment: today, tomorrow or a weekday, with an hour.
	/// </summary>
	/// <param name="moment">The moment.</param>
	/// <returns>The argument.</returns>
	public static ReasonArgument Moment(PaidMoment moment) => new MomentArgument(moment);

	/// <summary>
	/// Creates a distance.
	/// </summary>
	/// <param name="metres">The distance in whole metres.</param>
	/// <returns>The argument.</returns>
	public static ReasonArgument Metres(long metres) => new MetresArgument(metres);

	/// <summary>
	/// Creates a parking rule, written as its paid days and hours.
	/// </summary>
	/// <param name="rule">The rule.</param>
	/// <returns>The argument.</returns>
	public static ReasonArgument Rule(ParkingRule rule)
	{
		ArgumentNullException.ThrowIfNull(rule);
		return new RuleArgument(rule);
	}

	/// <summary>
	/// Creates a zone colour.
	/// </summary>
	/// <param name="colourCode">The <c>typreg</c> colour code, or <see langword="null"/> when it is not known.</param>
	/// <returns>The argument.</returns>
	public static ReasonArgument Colour(int? colourCode) => new ColourArgument(colourCode);

	/// <summary>
	/// Creates a reservation type of a parking space.
	/// </summary>
	/// <param name="reservationType">The <c>typres</c> value.</param>
	/// <returns>The argument.</returns>
	public static ReasonArgument Reservation(int reservationType) => new ReservationArgument(reservationType);

	/// <summary>
	/// Creates a text that comes from a source and is shown as it is, such as a sign condition or the title of roadworks.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns>The argument.</returns>
	public static ReasonArgument Raw(string text) => new RawArgument(text);

	/// <summary>
	/// Creates the rules of a street, one line per source.
	/// </summary>
	/// <param name="lines">The lines.</param>
	/// <returns>The argument.</returns>
	public static ReasonArgument Rules(IEnumerable<RuleLine> lines)
	{
		ArgumentNullException.ThrowIfNull(lines);
		return new RulesArgument(lines.ToArray());
	}

	/// <summary>
	/// Creates a reason that is part of another one.
	/// </summary>
	/// <param name="reason">The inner reason.</param>
	/// <returns>The argument.</returns>
	public static ReasonArgument Nested(DecisionReason reason)
	{
		ArgumentNullException.ThrowIfNull(reason);
		return new NestedArgument(reason);
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A place with its French and Dutch name: a street, a municipality or an area.
	/// </summary>
	/// <param name="French">The French name.</param>
	/// <param name="Dutch">The Dutch name.</param>
	public sealed record NameArgument(string French, string Dutch) : ReasonArgument;

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A list of house numbers.
	/// </summary>
	/// <param name="Numbers">The numbers as written on the houses.</param>
	public sealed record HouseNumbersArgument(IReadOnlyList<string> Numbers) : ReasonArgument
	{
		#region Public Methods
		/// <summary>
		/// Determines whether another argument lists the same numbers in the same order.
		/// </summary>
		/// <param name="other">The argument to compare with.</param>
		/// <returns><see langword="true"/> when the lists are equal.</returns>
		public bool Equals(HouseNumbersArgument? other) => other is not null && Numbers.SequenceEqual(other.Numbers, StringComparer.Ordinal);

		/// <summary>
		/// Gets a hash code that agrees with <see cref="Equals(HouseNumbersArgument?)"/>.
		/// </summary>
		/// <returns>The hash code.</returns>
		public override int GetHashCode() => Numbers.Aggregate(0, (hash, number) => HashCode.Combine(hash, number));
		#endregion
	}

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A calendar date, kept as <c>yyyy-MM-dd</c> text because a source may send a date that is not valid.
	/// </summary>
	/// <param name="Iso">The date as <c>yyyy-MM-dd</c>, or empty when it is not known.</param>
	public sealed record DateArgument(string Iso) : ReasonArgument;

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A moment: today, tomorrow or a weekday, with an hour.
	/// </summary>
	/// <param name="Value">The moment.</param>
	public sealed record MomentArgument(PaidMoment Value) : ReasonArgument;

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A distance in whole metres.
	/// </summary>
	/// <param name="Value">The distance.</param>
	public sealed record MetresArgument(long Value) : ReasonArgument;

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A parking rule, written as its paid days and hours.
	/// </summary>
	/// <param name="Value">The rule.</param>
	public sealed record RuleArgument(ParkingRule Value) : ReasonArgument;

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A zone colour by its code.
	/// </summary>
	/// <param name="Code">The <c>typreg</c> colour code, or <see langword="null"/> when it is not known.</param>
	public sealed record ColourArgument(int? Code) : ReasonArgument;

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The reservation type of a parking space by its code.
	/// </summary>
	/// <param name="Type">The <c>typres</c> value.</param>
	public sealed record ReservationArgument(int Type) : ReasonArgument;

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A text from a source, shown as it is.
	/// </summary>
	/// <param name="Text">The text.</param>
	public sealed record RawArgument(string Text) : ReasonArgument;

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The rules of a street, one line per source.
	/// </summary>
	/// <param name="Lines">The lines.</param>
	public sealed record RulesArgument(IReadOnlyList<RuleLine> Lines) : ReasonArgument
	{
		#region Public Methods
		/// <summary>
		/// Determines whether another argument holds the same lines in the same order.
		/// </summary>
		/// <param name="other">The argument to compare with.</param>
		/// <returns><see langword="true"/> when the lines are equal.</returns>
		public bool Equals(RulesArgument? other) => other is not null && Lines.SequenceEqual(other.Lines);

		/// <summary>
		/// Gets a hash code that agrees with <see cref="Equals(RulesArgument?)"/>.
		/// </summary>
		/// <returns>The hash code.</returns>
		public override int GetHashCode() => Lines.Aggregate(0, (hash, line) => HashCode.Combine(hash, line));
		#endregion
	}

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A reason inside another one, for example the reason of the card scope inside a decision.
	/// </summary>
	/// <param name="Reason">The inner reason.</param>
	public sealed record NestedArgument(DecisionReason Reason) : ReasonArgument;
	#endregion
}
