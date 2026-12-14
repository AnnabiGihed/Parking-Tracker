using ParkingTracker.Domain.Features.Accounts.Errors;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.Accounts.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A language the app offers: English (the default and the fallback), French or Dutch. It is written as its two-letter code and any other value is refused.
/// </summary>
public sealed record AppLanguage
{
	#region Static Instances
	/// <summary>
	/// English, the neutral language of the resources and the default.
	/// </summary>
	public static readonly AppLanguage English = new("en");

	/// <summary>
	/// French.
	/// </summary>
	public static readonly AppLanguage French = new("fr");

	/// <summary>
	/// Dutch.
	/// </summary>
	public static readonly AppLanguage Dutch = new("nl");

	/// <summary>
	/// Every language the app offers, English first.
	/// </summary>
	public static readonly IReadOnlyList<AppLanguage> All = [English, French, Dutch];
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AppLanguage"/> class.
	/// </summary>
	/// <param name="code">The two-letter lowercase code.</param>
	private AppLanguage(string code)
	{
		Code = code;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the language used when none is chosen or the phone's language is not offered.
	/// </summary>
	public static AppLanguage Default => English;

	/// <summary>
	/// Gets the two-letter lowercase code: <c>en</c>, <c>fr</c> or <c>nl</c>.
	/// </summary>
	public string Code { get; }
	#endregion

	#region Factory Methods
	/// <summary>
	/// Reads a language from its code, ignoring case and surrounding spaces.
	/// </summary>
	/// <param name="code">The code, such as <c>nl</c>.</param>
	/// <returns>The language, or a failure when the code is missing or not offered.</returns>
	public static Result<AppLanguage> Parse(string? code)
	{
		var trimmed = code?.Trim();
		var language = All.FirstOrDefault(candidate => string.Equals(candidate.Code, trimmed, StringComparison.OrdinalIgnoreCase));

		return language is null
			? Result.Failure<AppLanguage>(AccountErrors.LanguageUnsupported)
			: language;
	}
	#endregion

	#region Overrides
	/// <inheritdoc />
	public override string ToString()
	{
		return Code;
	}
	#endregion
}
