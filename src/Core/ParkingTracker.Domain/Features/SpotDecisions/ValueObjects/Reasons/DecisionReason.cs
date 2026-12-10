namespace ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One sentence of an answer as a code with typed arguments, so that the Domain stays free of any language: the
///              Application layer writes it in the language of the user. Two reasons are equal when their codes and arguments are,
///              which lets tests and the shadow compare work on codes.
/// </summary>
/// <param name="Code">Which sentence applies.</param>
/// <param name="Arguments">The values the sentence needs, in the order of its placeholders.</param>
public sealed record DecisionReason(ReasonCode Code, IReadOnlyList<ReasonArgument> Arguments)
{
	#region Factory Methods
	/// <summary>
	/// Creates a reason.
	/// </summary>
	/// <param name="code">Which sentence applies.</param>
	/// <param name="arguments">The values the sentence needs, in the order of its placeholders.</param>
	/// <returns>The reason.</returns>
	public static DecisionReason Of(ReasonCode code, params ReasonArgument[] arguments) => new(code, arguments);
	#endregion

	#region Public Methods
	/// <summary>
	/// Determines whether another reason has the same code and arguments.
	/// </summary>
	/// <param name="other">The reason to compare with.</param>
	/// <returns><see langword="true"/> when both say the same.</returns>
	public bool Equals(DecisionReason? other)
	{
		return other is not null && Code == other.Code && Arguments.SequenceEqual(other.Arguments);
	}

	/// <summary>
	/// Gets a hash code that agrees with <see cref="Equals(DecisionReason?)"/>.
	/// </summary>
	/// <returns>The hash code.</returns>
	public override int GetHashCode()
	{
		var hash = new HashCode();
		hash.Add(Code);
		foreach (var argument in Arguments)
		{
			hash.Add(argument);
		}

		return hash.ToHashCode();
	}
	#endregion
}
