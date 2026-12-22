namespace ParkingTracker.Domain.Features.VehicleCatalogue.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The shape of a stable vehicle make code, such as <c>mercedes-benz</c> or <c>lynk-co</c>: lower-case letters and digits
///              in groups joined by single hyphens, at most <see cref="MaximumLength"/> characters. It lets the server refuse a
///              malformed code before it reads the catalogue (ADR-0048); whether a well-formed code is a published make is not
///              decided here.
/// </summary>
public static class VehicleMakeCodeFormat
{
	#region Constants
	/// <summary>
	/// The largest number of characters of a make code; the longest curated code is 13.
	/// </summary>
	public const int MaximumLength = 40;
	#endregion

	#region Public Methods
	/// <summary>
	/// Tells whether a text has the shape of a make code.
	/// </summary>
	/// <param name="code">The text, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> for a code of lower-case ASCII letters and digits in hyphen-separated groups, within the length limit.</returns>
	public static bool IsValid(string? code)
	{
		if (string.IsNullOrEmpty(code) || code.Length > MaximumLength)
		{
			return false;
		}

		var previousWasHyphen = true;
		foreach (var character in code)
		{
			var isHyphen = character == '-';
			if (isHyphen && previousWasHyphen)
			{
				return false;
			}

			if (!isHyphen && !char.IsAsciiLetterLower(character) && !char.IsAsciiDigit(character))
			{
				return false;
			}

			previousWasHyphen = isHyphen;
		}

		return !previousWasHyphen;
	}
	#endregion
}
