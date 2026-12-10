using System.Globalization;
using ParkingTracker.Domain.Features.CoverageAreas.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The code of a coverage area: the lower-case slug of a municipality ID of the reference data (<c>bruxelles</c>,
///              <c>ixelles</c>), or <c>region</c>. It names the refresh jobs and keys the snapshots, so its shape is checked here;
///              that a municipality slug exists in the reference data is the caller's check, except for the codes made from a national code,
///              which are the reference data's own ids.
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

	/// <summary>
	/// The UrbIS identifier of the first municipality, Anderlecht.
	/// </summary>
	private const int UrbisIdBase = 7100;

	/// <summary>
	/// The step between the UrbIS identifiers of two consecutive national codes.
	/// </summary>
	private const int UrbisIdStep = 100;

	/// <summary>
	/// The national code of the first municipality, Anderlecht.
	/// </summary>
	private const int FirstNationalCode = 21001;
	#endregion

	#region Static Instances
	/// <summary>
	/// The code of the region area.
	/// </summary>
	public static readonly AreaCode Region = new(RegionValue);

	/// <summary>
	/// The area code of each municipality by its national (NIS) code, the slugs of the reference data of the municipalities.
	/// </summary>
	private static readonly Dictionary<string, string> MunicipalityByNationalCode = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["21001"] = "anderlecht",
		["21002"] = "auderghem",
		["21003"] = "berchem",
		["21004"] = "bruxelles",
		["21005"] = "etterbeek",
		["21006"] = "evere",
		["21007"] = "forest",
		["21008"] = "ganshoren",
		["21009"] = "ixelles",
		["21010"] = "jette",
		["21011"] = "koekelberg",
		["21012"] = "molenbeek",
		["21013"] = "saint-gilles",
		["21014"] = "saint-josse",
		["21015"] = "schaerbeek",
		["21016"] = "uccle",
		["21017"] = "watermael",
		["21018"] = "woluwe-lambert",
		["21019"] = "woluwe-pierre",
	};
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

	/// <summary>
	/// Gets the national (NIS) code of the municipality, for example <c>21004</c>, or <see langword="null"/> for the region and for a
	/// code that is not one of the 19 municipalities.
	/// </summary>
	public string? NationalCode => MunicipalityByNationalCode.FirstOrDefault(pair => string.Equals(pair.Value, Value, StringComparison.Ordinal)).Key;

	/// <summary>
	/// Gets the UrbIS identifier of the municipality, <c>7100 + 100 x (national code - 21001)</c>, or <see langword="null"/> when
	/// <see cref="NationalCode"/> is.
	/// </summary>
	public int? UrbisId => NationalCode is { } national ? UrbisIdBase + (UrbisIdStep * (int.Parse(national, CultureInfo.InvariantCulture) - FirstNationalCode)) : null;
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

	/// <summary>
	/// Gets the number of municipalities with a national (NIS) code: a complete set of outlines has exactly this many.
	/// </summary>
	public static int MunicipalityCount => MunicipalityByNationalCode.Count;

	/// <summary>
	/// Creates the code of a municipality from its national (NIS) code, which UrbIS gives its municipality outlines.
	/// </summary>
	/// <param name="nationalCode">The national code, for example <c>21004</c>.</param>
	/// <returns>The code, or a <see cref="CoverageAreaErrors.NationalCodeUnknown"/> failure.</returns>
	public static Result<AreaCode> FromNationalCode(string? nationalCode)
	{
		return nationalCode is not null && MunicipalityByNationalCode.TryGetValue(nationalCode, out var slug)
			? new AreaCode(slug)
			: Result.Failure<AreaCode>(CoverageAreaErrors.NationalCodeUnknown);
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
