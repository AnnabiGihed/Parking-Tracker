namespace ParkingTracker.ShadowCompare.Features.Comparison;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Classifies two views of the same question. Pure: no clock, no I/O. A side that cannot verify because a source failed or
///              was not fresh makes the pair not comparable; a CantVerify caused by the question itself (no card) is compared like
///              any other answer. Otherwise the pair is the same when everything agrees, a lag when only the notes differ, and different
///              in every other case.
/// </summary>
public static class ShadowClassifier
{
	#region Public Methods
	/// <summary>
	/// Classifies a pair.
	/// </summary>
	/// <param name="upstream">What the engine on the upstream sources answered.</param>
	/// <param name="server">What the engine on the published data answered.</param>
	/// <returns>The class of the pair.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static ComparisonClass Classify(ShadowView upstream, ShadowView server)
	{
		ArgumentNullException.ThrowIfNull(upstream);
		ArgumentNullException.ThrowIfNull(server);
		if (upstream.CannotVerifyBecauseOfASource || server.CannotVerifyBecauseOfASource)
		{
			return ComparisonClass.NotComparable;
		}

		var sameAnswer = upstream.Verdict == server.Verdict
			&& string.Equals(upstream.ZoneId, server.ZoneId, StringComparison.Ordinal)
			&& string.Equals(upstream.Tariff, server.Tariff, StringComparison.Ordinal)
			&& string.Equals(upstream.Detail, server.Detail, StringComparison.Ordinal);
		if (!sameAnswer)
		{
			return ComparisonClass.Different;
		}

		return upstream.Notes.SequenceEqual(server.Notes, StringComparer.Ordinal) ? ComparisonClass.Same : ComparisonClass.Lag;
	}
	#endregion
}
