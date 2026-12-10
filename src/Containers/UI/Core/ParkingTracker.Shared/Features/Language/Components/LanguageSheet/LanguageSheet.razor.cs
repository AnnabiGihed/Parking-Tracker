using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.Language;

namespace ParkingTracker.Shared.Features.Language.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The small bottom sheet where the user chooses the language of the app: English, Français or Nederlands, each written in its own
///              language, with the one in use checked (ui-design.md section 5.5). A choice is written to the account first; the sheet closes and
///              the page loads again only when that worked. Offline the choices are disabled and the sheet says why, and a failed write keeps the
///              sheet open with the reason. It is shown through the <c>DialogBridge</c>, which also closes it with the back button of the phone.
/// </summary>
public sealed partial class LanguageSheet : ViewModelComponent<LanguageViewModel>
{
	#region Event Handlers
	/// <summary>
	/// Handles a tap on a choice: the view model writes it to the account and, when that worked, applies it and closes the sheet.
	/// </summary>
	/// <param name="language">The language that was tapped.</param>
	/// <returns>A task that completes when the choice was handled.</returns>
	private Task OnChooseAsync(AppLanguage language) => ViewModel.ChooseAsync(language);
	#endregion
}
