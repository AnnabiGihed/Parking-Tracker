using ParkingTracker.Domain.Features.CoverageAreas.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The rule a new dataset must pass before it replaces the published one: it has rows, and it did not lose more than a
///              share of the published row count (20 % unless configured otherwise for the source). An empty or truncated upstream
///              answer would otherwise erase zones and read as "unregulated, free for everyone".
/// </summary>
public sealed record PublicationGuard
{
	#region Constants
	/// <summary>
	/// The largest drop accepted when the source has no setting of its own, in percent.
	/// </summary>
	public const int DefaultMaximumDropPercent = 20;
	#endregion

	#region Static Instances
	/// <summary>
	/// The guard that accepts a drop of at most 20 %.
	/// </summary>
	public static readonly PublicationGuard Default = new(DefaultMaximumDropPercent);
	#endregion

	#region Properties
	/// <summary>
	/// Gets the largest drop of the row count accepted, in percent of the published count, from 0 to 100.
	/// </summary>
	public int MaximumDropPercent { get; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PublicationGuard"/> class.
	/// </summary>
	/// <param name="maximumDropPercent">The checked largest drop, in percent.</param>
	private PublicationGuard(int maximumDropPercent)
	{
		MaximumDropPercent = maximumDropPercent;
	}
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates the guard of a source with its own largest drop.
	/// </summary>
	/// <param name="maximumDropPercent">The largest drop accepted, in percent, from 0 to 100.</param>
	/// <returns>The guard, or a <see cref="CoverageAreaErrors.GuardDropInvalid"/> failure.</returns>
	public static Result<PublicationGuard> Create(int maximumDropPercent)
	{
		return maximumDropPercent is >= 0 and <= 100
			? new PublicationGuard(maximumDropPercent)
			: Result.Failure<PublicationGuard>(CoverageAreaErrors.GuardDropInvalid);
	}
	#endregion

	#region Domain Behaviours
	/// <summary>
	/// Checks a candidate row count against the published one. A drop of exactly the maximum is accepted; growth always is.
	/// </summary>
	/// <param name="publishedRowCount">The row count of the published dataset, or <see langword="null"/> when there is none.</param>
	/// <param name="candidateRowCount">The row count of the candidate.</param>
	/// <returns>
	/// Success, or a failure with the <see cref="FailureCode.GuardRejected"/> code: <see cref="CoverageAreaErrors.GuardNoRows"/>
	/// for an empty candidate, <see cref="CoverageAreaErrors.GuardDropTooLarge"/> for a drop beyond the maximum.
	/// </returns>
	public Result Check(int? publishedRowCount, int candidateRowCount)
	{
		if (candidateRowCount <= 0)
		{
			return Result.Failure(CoverageAreaErrors.GuardNoRows);
		}

		if (publishedRowCount is not { } published || published <= candidateRowCount)
		{
			return Result.Success();
		}

		// Integer cross-multiplication keeps a drop of exactly the maximum accepted, which a floating-point ratio can miss.
		var dropTimesHundred = (long)(published - candidateRowCount) * 100;
		return dropTimesHundred > (long)MaximumDropPercent * published
			? Result.Failure(CoverageAreaErrors.GuardDropTooLarge(published, candidateRowCount, MaximumDropPercent))
			: Result.Success();
	}
	#endregion
}
