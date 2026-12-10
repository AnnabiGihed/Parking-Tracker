using ParkingTracker.Domain.Features.CoverageAreas.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Why a refresh step or a run failed, as a dotted code such as <c>ParkingBrussels.Timeout</c> or
///              <c>Refresh.GuardRejected</c>: the same codes the clients use for a failed source, so the admin app and the alerts
///              read one vocabulary.
/// </summary>
public sealed record FailureCode
{
	#region Constants
	/// <summary>
	/// The code of a dataset refused by the publication guard.
	/// </summary>
	public const string GuardRejectedValue = "Refresh.GuardRejected";

	/// <summary>
	/// The code of a run that finished without a step for a required source.
	/// </summary>
	public const string SourceMissingValue = "Refresh.SourceMissing";

	/// <summary>
	/// The code of a run left running by a host that stopped.
	/// </summary>
	public const string AbandonedValue = "Refresh.Abandoned";

	/// <summary>
	/// The longest code accepted.
	/// </summary>
	private const int MaximumLength = 100;
	#endregion

	#region Static Instances
	/// <summary>
	/// A dataset refused by the publication guard.
	/// </summary>
	public static readonly FailureCode GuardRejected = new(GuardRejectedValue);

	/// <summary>
	/// A run that finished without a step for a required source.
	/// </summary>
	public static readonly FailureCode SourceMissing = new(SourceMissingValue);

	/// <summary>
	/// A run left running by a host that stopped.
	/// </summary>
	public static readonly FailureCode Abandoned = new(AbandonedValue);
	#endregion

	#region Properties
	/// <summary>
	/// Gets the dotted code: two or more segments, each a capital letter followed by letters and digits.
	/// </summary>
	public string Value { get; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="FailureCode"/> class.
	/// </summary>
	/// <param name="value">The checked code.</param>
	private FailureCode(string value)
	{
		Value = value;
	}
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates a failure code from its text.
	/// </summary>
	/// <param name="text">The dotted code.</param>
	/// <returns>The code, or a <see cref="CoverageAreaErrors.FailureCodeInvalid"/> failure.</returns>
	public static Result<FailureCode> Create(string? text)
	{
		return IsDottedCode(text) ? new FailureCode(text!) : Result.Failure<FailureCode>(CoverageAreaErrors.FailureCodeInvalid);
	}
	#endregion

	#region Overrides
	/// <inheritdoc />
	public override string ToString() => Value;
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether a text is a dotted code of two or more capitalised segments of letters and digits.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns><see langword="true"/> when the text has that shape.</returns>
	private static bool IsDottedCode(string? text)
	{
		if (text is null || text.Length > MaximumLength)
		{
			return false;
		}

		var segments = text.Split('.');
		return segments.Length >= 2 && segments.All(IsSegment);
	}

	/// <summary>
	/// Tells whether a segment is a capital letter followed by letters and digits.
	/// </summary>
	/// <param name="segment">The segment.</param>
	/// <returns><see langword="true"/> when the segment has that shape.</returns>
	private static bool IsSegment(string segment)
	{
		return segment.Length > 0 && char.IsAsciiLetterUpper(segment[0]) && segment.All(char.IsAsciiLetterOrDigit);
	}
	#endregion
}
