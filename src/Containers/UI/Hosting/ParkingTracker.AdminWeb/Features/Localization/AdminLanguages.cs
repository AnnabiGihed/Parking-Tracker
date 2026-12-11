namespace ParkingTracker.AdminWeb.Features.Localization;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The languages of the admin app (ADR-0044): English, French and Dutch, the same codes as the API stores with an account.
///              English is the default, for a visitor whose browser asks for none of the three.
/// </summary>
public static class AdminLanguages
{
	#region Static Instances
	/// <summary>
	/// The language codes; the first one is the default.
	/// </summary>
	public static readonly IReadOnlyList<string> All = ["en", "fr", "nl"];
	#endregion

	#region Properties
	/// <summary>
	/// Gets the code of the default language.
	/// </summary>
	public static string Default => All[0];
	#endregion

	#region Public Methods
	/// <summary>
	/// Tells whether a code is one of the languages of the app.
	/// </summary>
	/// <param name="code">The code, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> for <c>en</c>, <c>fr</c> or <c>nl</c>.</returns>
	public static bool IsSupported(string? code) => code is not null && All.Contains(code, StringComparer.Ordinal);
	#endregion
}
