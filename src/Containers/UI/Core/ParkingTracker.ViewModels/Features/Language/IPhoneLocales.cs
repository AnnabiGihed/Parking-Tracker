namespace ParkingTracker.ViewModels.Features.Language;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The languages the user set on the phone, in the order of preference (ADR-0044, section 3), so that the app starts in the
///              first one it offers when no language was chosen yet. The host implements it over the locale list of the system.
/// </summary>
public interface IPhoneLocales
{
	#region Methods
	/// <summary>
	/// Lists the language tags of the phone, most preferred first.
	/// </summary>
	/// <returns>The tags as the system writes them, for example <c>nl-BE</c> or <c>en</c>; empty when the system gives none.</returns>
	IReadOnlyList<string> PreferredTags();
	#endregion
}
