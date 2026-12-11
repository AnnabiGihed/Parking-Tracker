using System.Globalization;
using Microsoft.AspNetCore.Components;

namespace ParkingTracker.AdminWeb.Features.Shell;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The layout of every page: the title, the navigation, the language menu (a plain form post that changes the
///              language of the account and of the cookie), the sign-out button (a plain form post with an antiforgery token,
///              because the sign-out clears the cookie, which a circuit cannot do), the host of the Radzen dialogs and
///              notifications, and the alerts banner above the page.
/// </summary>
public sealed partial class MainLayout : LayoutComponentBase
{
	#region Injected Services
	/// <summary>
	/// Gets or sets the navigation manager.
	/// </summary>
	[Inject]
	private NavigationManager Navigation { get; set; } = default!;
	#endregion

	#region Parameters
	/// <summary>
	/// Gets or sets the values of the sign-out form, cascaded from <see cref="Routes"/>.
	/// </summary>
	[CascadingParameter]
	private SignOutForm SignOut { get; set; } = new(string.Empty, string.Empty);
	#endregion

	#region Properties
	/// <summary>
	/// Gets the page the language form returns to: the current path and query, so that the page reloads in the new language.
	/// </summary>
	private string ReturnUrl => "/" + Navigation.ToBaseRelativePath(Navigation.Uri);
	#endregion

	#region Private Helpers
	/// <summary>
	/// Marks the button of the language the app is shown in, for assistive technology.
	/// </summary>
	/// <param name="language">The language code of the button.</param>
	/// <returns><c>true</c> for the current language, else <see langword="null"/>, which leaves the attribute out.</returns>
	private static string? CurrentFor(string language) => string.Equals(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, language, StringComparison.Ordinal) ? "true" : null;
	#endregion
}
