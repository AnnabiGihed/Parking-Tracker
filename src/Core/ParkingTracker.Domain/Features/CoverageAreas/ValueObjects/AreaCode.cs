using ParkingTracker.Domain.Features.CoverageAreas.Errors;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The code of a coverage area: the lower-case slug of a municipality ID of the reference data (<c>bruxelles</c>,
///              <c>ixelles</c>), or <c>region</c>. It names the refresh jobs and keys the snapshots, so its shape is checked here;
///              that a municipality slug exists in the reference data is the caller's check.
/// </summary>
public sealed record AreaCode
{
	#region Constants
	/// <summary>
	/// The code of the region area.
	/// </summary>
	public const string RegionValue = "region";

	/// <summary>
	/// The longest code accepted.
	/// </summary>
	private const int MaximumLength = 40;
	#endregion

	#region Static Instances
	/// <summary>
	/// The code of the region area.
	/// </summary>
	public static readonly AreaCode Region = new(RegionValue);
	#endregion

	#region Properties
	/// <summary>
	/// Gets the slug: lower-case letters, digits and single hyphens, starting with a letter.
	/// </summary>
	public string Value { get; }

	/// <summary>
	/// Gets a value indicating whether the code is the one of the region area.
	/// </summary>
	public bool IsRegion => string.Equals(Value, RegionValue, StringComparison.Ordinal);
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AreaCode"/> class.
	/// </summary>
	/// <param name="value">The checked slug.</param>
	private AreaCode(string value)
	{
		Value = value;
	}
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates an area code from its text.
	/// </summary>
	/// <param name="text">The slug.</param>
	/// <returns>The code, or a <see cref="CoverageAreaErrors.AreaCodeInvalid"/> failure.</returns>
	public static Result<AreaCode> Create(string? text)
	{
		return IsSlug(text) ? new AreaCode(text!) : Result.Failure<AreaCode>(CoverageAreaErrors.AreaCodeInvalid);
	}
	#endregion

	#region Overrides
	/// <inheritdoc />
	public override string ToString() => Value;
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether a text is a slug: 1 to 40 characters, a lower-case letter first, then lower-case letters, digits and single
	/// hyphens, never a hyphen last.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns><see langword="true"/> when the text is a slug.</returns>
	private static bool IsSlug(string? text)
	{
		if (text is null || text.Length is 0 or > MaximumLength || !char.IsAsciiLetterLower(text[0]) || text[^1] == '-')
		{
			return false;
		}

		return text.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-')
			&& !text.Contains("--", StringComparison.Ordinal);
	}
	#endregion
}
